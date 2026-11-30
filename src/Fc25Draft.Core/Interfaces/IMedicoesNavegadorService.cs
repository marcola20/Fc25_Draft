namespace Fc25Draft.Core.Interfaces;

/// <summary>Os números de velocidade medidos no navegador de quem usa o site (tela /admin/desempenho).</summary>
public interface IMedicoesNavegadorService
{
    /// <summary>Guarda um lote vindo de um navegador (já validado) e apaga as medições velhas uma vez por dia.</summary>
    Task RegistrarAsync(IReadOnlyCollection<MedicaoRecebida> medicoes, CancellationToken ct);

    /// <summary>p75/p95 de cada página × métrica × aparelho desde <paramref name="desde"/>; Pagina "*" é o site todo.</summary>
    Task<IReadOnlyList<ResumoMedicao>> ResumoAsync(DateTime desde, CancellationToken ct);
}

public sealed record MedicaoRecebida(string Pagina, string Metrica, double Valor, string Aparelho, string? Rede);

public sealed class ResumoMedicao
{
    public string Pagina { get; set; } = null!;
    public string Metrica { get; set; } = null!;
    public string Aparelho { get; set; } = null!;
    public int Quantas { get; set; }
    public double P75 { get; set; }
    public double P95 { get; set; }
}
