using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Interfaces;

/// <summary>CBFV Academy System (fase 1): academias, concessão por leilão, influência, caixa da academia e cobranças.</summary>
public interface IAcademiaService
{
    /// <summary>Temporada atual (a da Série A/B em andamento).</summary>
    Task<int?> TemporadaAtualAsync(CancellationToken ct);

    // ── Leitura ────────────────────────────────────────────────────────────────
    /// <param name="token">Token de quem vê (dono vê o caixa da própria academia).</param>
    /// <param name="principal">Admin principal vê o caixa de todas.</param>
    Task<IReadOnlyList<AcademiaResumoDto>> ListarAsync(string? token, bool principal, CancellationToken ct);

    Task<AcademiaDetalheDto?> DetalheAsync(Guid academiaId, string? token, bool principal, CancellationToken ct);

    /// <summary>
    /// Página pública de uma academia, pelo id dela ou do time da base. Sem caixa, departamentos, potencial ou propostas dos
    /// outros; o token só diz se quem vê é dono e quais propostas são dele.
    /// </summary>
    Task<AcademiaPaginaDto?> PaginaAsync(Guid id, string? token, CancellationToken ct);

    /// <summary>A academia dona deste time da Liga de Base; nulo para clube comum.</summary>
    Task<Guid?> AcademiaDoTimeAsync(Guid teamId, CancellationToken ct);

    // ── Admin: cadastro e elenco ─────────────────────────────────────────────────
    /// <summary>Cria as 10 academias (uma por time da Liga de Base) que ainda não existem. Retorna quantas criou.</summary>
    Task<int> CriarPadraoAsync(CancellationToken ct);

    Task SalvarAsync(Guid academiaId, string nome, CategoriaAcademia categoria, int vagas, CancellationToken ct);

    Task<IReadOnlyList<AcademiaCandidatoDto>> CandidatosAsync(Guid academiaId, string? busca, CancellationToken ct);

    /// <summary>Lota jogadores sem clube na academia (atleta 15–23 dentro das vagas; complemento 24–25, até 4).</summary>
    Task<int> LotarAsync(Guid academiaId, IReadOnlyCollection<int> playerIds, bool complemento, CancellationToken ct);

    Task RemoverVinculoAsync(Guid vinculoId, CancellationToken ct);

    Task AjustarSaldoAsync(Guid academiaId, decimal valor, string motivo, CancellationToken ct);

    // ── Treinador da base ───────────────────────────────────────────────────────
    /// <summary>Treinadores ativos que podem escalar um time da base (nome e clube atual, se tiver).</summary>
    Task<IReadOnlyList<(Guid TreinadorId, string Nome, string? Clube)>> TreinadoresParaBaseAsync(CancellationToken ct);

    /// <summary>Põe (ou tira, com nulo) o treinador e o auxiliar que escalam o time da base da academia, junto com os donos.</summary>
    Task DefinirTreinadorDaBaseAsync(Guid academiaId, Guid? treinadorId, Guid? auxiliarId, CancellationToken ct);

    /// <summary>Vitrine pública: academia de cada time da base e de cada atleta, complementos e quem aceita proposta.</summary>
    Task<AcademiaVitrineDto> VitrineAsync(CancellationToken ct);

    /// <summary>Os times da base que o treinador do token escala por indicação da CBFV.</summary>
    Task<IReadOnlyList<(Guid TimeBaseId, string TimeBase, string Academia, bool Auxiliar)>> BasesQueTreinoAsync(string? token, CancellationToken ct);

    // ── Influência ─────────────────────────────────────────────────────────────
    Task<IReadOnlyList<AcademiaInfluenciaDto>> InfluenciasAsync(int temporada, bool principal, CancellationToken ct);

    /// <summary>Calcula e congela. Recalcular só enquanto não houver lance na temporada.</summary>
    Task<IReadOnlyList<AcademiaInfluenciaDto>> CalcularInfluenciaAsync(int temporada, CancellationToken ct);

    // ── Leilão da concessão (admin) ─────────────────────────────────────────────
    /// <summary>Abre o leilão; <paramref name="fechaEmUtc"/> nulo = sem relógio (o admin encerra na mão).</summary>
    Task AbrirLeilaoAsync(Guid academiaId, DateTime? fechaEmUtc, CancellationToken ct);
    /// <summary>Muda a hora de fechar de todos os leilões abertos. Devolve quantos.</summary>
    Task<int> DefinirFechamentoAsync(DateTime fechaEmUtc, CancellationToken ct);
    /// <summary>Encerra os leilões cujo relógio acabou (chamado de minuto em minuto). Devolve os resumos.</summary>
    Task<IReadOnlyList<string>> EncerrarVencidosAsync(CancellationToken ct);
    /// <summary>Leilões abertos para qualquer um ver (sem token): lances, quem está na frente e o relógio.</summary>
    Task<IReadOnlyList<AcademiaLeilaoDoClubeDto>> LeiloesAbertosAsync(CancellationToken ct);
    Task CancelarLeilaoAsync(Guid leilaoId, CancellationToken ct);
    /// <summary>Apaga todos os lances (e convites de parceria) dos leilões abertos, que seguem abertos; avisa os clubes. Devolve quantos.</summary>
    Task<int> ApagarLancesAbertosAsync(CancellationToken ct);
    /// <summary>Por atleta, os clubes que administram a academia dele agora (só os que estão em academia).</summary>
    Task<IReadOnlyDictionary<int, IReadOnlyList<Guid>>> DonosDosAtletasAsync(IReadOnlyCollection<int> playerIds, CancellationToken ct);
    Task<IReadOnlyList<AcademiaLanceDto>> LancesAsync(Guid leilaoId, CancellationToken ct);

    /// <summary>Fecha: maior lance válido vence (empate → maior influência → rodada final → sorteio), cobra e cria a concessão. Retorna o resumo.</summary>
    Task<string> EncerrarLeilaoAsync(Guid leilaoId, bool sortearEmpate, CancellationToken ct);

    /// <summary>Clubes que podem ter concessão (os do Power Ranking, sem os da base), por nome.</summary>
    Task<IReadOnlyList<(Guid TeamId, string Nome)>> ClubesAsync(CancellationToken ct);

    Task EncerrarConcessaoAsync(Guid concessaoId, string motivo, CancellationToken ct);

    // ── Clubes ─────────────────────────────────────────────────────────────────
    Task<AcademiaPainelDoClubeDto?> PainelDoClubeAsync(string? token, CancellationToken ct);

    /// <summary>
    /// A academia que o clube do token administra (página "Minha academia"), ou, para o admin, a escolhida em
    /// <paramref name="academiaId"/>. Nulo para quem não é dono.
    /// </summary>
    Task<MinhaAcademiaDto?> MinhaAcademiaAsync(string? token, Guid? academiaId, bool admin, bool principal, CancellationToken ct);
    Task DarLanceAsync(string? token, Guid leilaoId, decimal valor, Guid? parceiroId, int percentualAdministrador, CancellationToken ct);
    Task RetirarLanceAsync(string? token, Guid leilaoId, CancellationToken ct);
    Task ResponderParceriaAsync(string? token, Guid lanceId, bool aceita, CancellationToken ct);

    // ── Cobranças e virada ─────────────────────────────────────────────────────
    Task<IReadOnlyList<AcademiaCobrancaPreviaDto>> PreviaManutencaoAsync(int temporada, CancellationToken ct);
    Task<int> CobrarManutencaoAsync(int temporada, CancellationToken ct);
    Task<IReadOnlyList<AcademiaCobrancaPreviaDto>> PreviaImpostoAsync(int temporada, CancellationToken ct);
    Task<int> CobrarImpostoAsync(int temporada, CancellationToken ct);
    Task<IReadOnlyList<AcademiaSaidaPorIdadeDto>> SaidasPorIdadeAsync(CancellationToken ct);
    Task<int> TirarPorIdadeAsync(CancellationToken ct);
}
