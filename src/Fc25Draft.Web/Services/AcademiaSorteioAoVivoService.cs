using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;

namespace Fc25Draft.Web.Services;

/// <summary>Academia na tela do sorteio (o escudo vem do time da Liga de Base).</summary>
public sealed record AcademiaNoSorteioAoVivo(Guid AcademiaId, string Nome, CategoriaAcademia Categoria, string TimeBaseNome, int Vagas, int Mantidos);

/// <summary>Um atleta saindo para uma academia. Sem potencial nem nota: a tela é pública.</summary>
public sealed record AtletaRevelado(int Ordem, NivelAtleta Nivel, int PlayerId, string Nome, string? Posicao, int? Idade, int Overall, Guid AcademiaId);

public sealed class AcademiaSorteioAoVivo
{
    public required int Temporada { get; init; }
    public required IReadOnlyList<AcademiaNoSorteioAoVivo> Academias { get; init; }
    public required IReadOnlyList<AtletaRevelado> Sequencia { get; init; }
    public required TimeSpan Intervalo { get; init; }

    public int Reveladas { get; set; }
    public DateTime? ProximaEmUtc { get; set; }
    public bool Pausado { get; set; }

    public int Total => Sequencia.Count;
    public bool Terminado => Reveladas >= Total;
    public AtletaRevelado? Ultimo => Reveladas > 0 ? Sequencia[Reveladas - 1] : null;
    public AtletaRevelado? Proximo => Terminado ? null : Sequencia[Reveladas];
    public IEnumerable<AtletaRevelado> JaRevelados => Sequencia.Take(Reveladas);
}

/// <summary>
/// Singleton que conduz o sorteio das academias ao vivo: o resultado já está gravado no banco (sorteio feito no admin);
/// aqui só se revela um atleta por vez, para todas as telas ao mesmo tempo (mesmo esquema do sorteio da Copa).
/// </summary>
public sealed class AcademiaSorteioAoVivoService : IDisposable
{
    private readonly object _lock = new();
    private CancellationTokenSource? _cts;

    public AcademiaSorteioAoVivo? Estado { get; private set; }

    public event Action? OnChange;

    public bool EmAndamento
    {
        get { lock (_lock) return Estado is { Terminado: false }; }
    }

    /// <summary>Monta a ordem da tela a partir do sorteio gravado (só quem ganhou academia, na ordem do sorteio).</summary>
    public static AcademiaSorteioAoVivo Montar(AcademiaDistribuicaoDto d, TimeSpan intervalo) => new()
    {
        Temporada = d.Temporada,
        Academias = d.Academias.Select(a => new AcademiaNoSorteioAoVivo(a.AcademiaId, a.Nome, a.Categoria, a.TimeBaseNome, a.Vagas, a.Mantidos)).ToList(),
        Sequencia = d.Atletas
            .Where(a => a.AcademiaSorteadaId is not null && a.OrdemSorteio is not null && a.Nivel is not null)
            .OrderBy(a => a.OrdemSorteio)
            .Select((a, i) => new AtletaRevelado(i + 1, a.Nivel!.Value, a.PlayerId, a.Nome, a.Posicao, a.Idade, a.Overall, a.AcademiaSorteadaId!.Value))
            .ToList(),
        Intervalo = intervalo,
        ProximaEmUtc = DateTime.UtcNow + intervalo
    };

    public void Iniciar(AcademiaDistribuicaoDto d, TimeSpan intervalo)
    {
        CancelarLoop();
        var estado = Montar(d, intervalo);
        lock (_lock) { Estado = estado; }
        Notificar();
        RodarDaqui(estado);
    }

    private void RodarDaqui(AcademiaSorteioAoVivo estado)
    {
        var cts = new CancellationTokenSource();
        lock (_lock) { _cts = cts; }
        _ = RodarAsync(estado, cts.Token);
    }

    private async Task RodarAsync(AcademiaSorteioAoVivo estado, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var espera = estado.ProximaEmUtc is DateTime p ? p - DateTime.UtcNow : estado.Intervalo;
                if (espera > TimeSpan.Zero) await Task.Delay(espera, ct);

                lock (_lock)
                {
                    if (ct.IsCancellationRequested || !ReferenceEquals(Estado, estado) || estado.Terminado || estado.Pausado) return;
                    estado.Reveladas++;
                    estado.ProximaEmUtc = estado.Terminado ? null : DateTime.UtcNow + estado.Intervalo;
                }

                Notificar();
                if (estado.Terminado) return;
            }
        }
        catch (OperationCanceledException)
        {
            // Pausado, revelado de uma vez ou tirado da tela pelo admin.
        }
    }

    public void Pausar()
    {
        CancelarLoop();
        lock (_lock)
        {
            if (Estado is not { Terminado: false } e) return;
            e.Pausado = true;
            e.ProximaEmUtc = null;
        }
        Notificar();
    }

    public void Continuar()
    {
        AcademiaSorteioAoVivo? estado;
        lock (_lock)
        {
            estado = Estado;
            if (estado is not { Terminado: false, Pausado: true }) return;
            estado.Pausado = false;
            estado.ProximaEmUtc = DateTime.UtcNow + estado.Intervalo;
        }
        Notificar();
        RodarDaqui(estado);
    }

    /// <summary>Revela o próximo agora (e segue o relógio a partir daí, se não estiver pausado).</summary>
    public void Proximo()
    {
        AcademiaSorteioAoVivo? estado;
        bool pausado;
        CancelarLoop();
        lock (_lock)
        {
            estado = Estado;
            if (estado is not { Terminado: false }) return;
            estado.Reveladas++;
            pausado = estado.Pausado;
            estado.ProximaEmUtc = estado.Terminado || pausado ? null : DateTime.UtcNow + estado.Intervalo;
        }
        Notificar();
        if (!pausado && !estado.Terminado) RodarDaqui(estado);
    }

    /// <summary>Revela o que falta do nível que está saindo agora.</summary>
    public void RevelarNivel()
    {
        AcademiaSorteioAoVivo? estado;
        bool pausado;
        CancelarLoop();
        lock (_lock)
        {
            estado = Estado;
            if (estado is not { Terminado: false } || estado.Proximo is not { } prox) return;
            while (!estado.Terminado && estado.Sequencia[estado.Reveladas].Nivel == prox.Nivel) estado.Reveladas++;
            pausado = estado.Pausado;
            estado.ProximaEmUtc = estado.Terminado || pausado ? null : DateTime.UtcNow + estado.Intervalo;
        }
        Notificar();
        if (!pausado && !estado.Terminado) RodarDaqui(estado);
    }

    public void RevelarTudo()
    {
        CancelarLoop();
        lock (_lock)
        {
            if (Estado is null) return;
            Estado.Reveladas = Estado.Total;
            Estado.ProximaEmUtc = null;
            Estado.Pausado = false;
        }
        Notificar();
    }

    /// <summary>Tira da tela (o sorteio gravado continua no banco).</summary>
    public void Limpar()
    {
        CancelarLoop();
        lock (_lock) { Estado = null; }
        Notificar();
    }

    private void CancelarLoop()
    {
        CancellationTokenSource? cts;
        lock (_lock)
        {
            cts = _cts;
            _cts = null;
        }
        cts?.Cancel();
        cts?.Dispose();
    }

    private void Notificar() => OnChange?.Invoke();

    public void Dispose() => CancelarLoop();
}
