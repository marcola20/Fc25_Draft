using Fc25Draft.Core.DTOs;

namespace Fc25Draft.Core.Interfaces;

/// <summary>
/// CBFV Academy System, fase 3: scout (relatórios de potencial), indicação de atletas, premiação da Liga de Base,
/// quitação/perdão de dívidas e revenda da concessão.
/// </summary>
public interface IAcademiaGestaoService
{
    // ── Clube ──────────────────────────────────────────────────────────────────
    /// <summary>Painel do clube: cota de scout, relatórios, indicações e dívidas. Nulo sem token/temporada ou sem nada a mostrar.</summary>
    Task<AcademiaGestaoDoClubeDto?> GestaoDoClubeAsync(string? token, CancellationToken ct);

    /// <summary>Atletas que o scout pode observar (em academia ou indicados pelo clube), pela busca no nome.</summary>
    Task<IReadOnlyList<AcademiaScoutAlvoDto>> AlvosDoScoutAsync(string? token, string? busca, CancellationToken ct);

    /// <summary>Usa um relatório da cota da temporada. Só o administrador da academia.</summary>
    Task<AcademiaScoutRelatorioDto> UsarScoutAsync(string? token, int playerId, CancellationToken ct);

    Task<IReadOnlyList<AcademiaIndicavelDto>> IndicaveisAsync(string? busca, CancellationToken ct);
    Task IndicarAsync(string? token, int playerId, string? observacao, CancellationToken ct);
    Task CancelarIndicacaoAsync(string? token, Guid indicacaoId, CancellationToken ct);

    /// <summary>Quita a manutenção em aberto: caixa da academia primeiro, depois os clubes da concessão que deve (tudo ou nada).</summary>
    /// <param name="admin">Admin quita por qualquer academia; clube só a das concessões que administra.</param>
    /// <summary>
    /// Muda a divisão dos custos da dupla (parte do administrador, 0–100). Se o outro sócio passaria a pagar mais, vira
    /// proposta que ele aceita ou recusa; se não, vale na hora. O admin da CBFV muda direto.
    /// </summary>
    Task<string> MudarDivisaoAsync(Guid academiaId, string? token, bool admin, int percentualAdministrador, CancellationToken ct);

    /// <summary>O outro sócio aceita ou recusa a divisão proposta.</summary>
    Task<string> ResponderDivisaoAsync(Guid academiaId, string? token, bool aceita, CancellationToken ct);

    /// <summary>Sobe e desce: o que vale na academia e, para o sócio, quem ele pode descer/subir e quantas vagas tem.</summary>
    Task<AcademiaSobeDesceDto> SobeDesceAsync(Guid academiaId, string? token, CancellationToken ct);

    /// <summary>O sócio desce um jogador do clube dele (até 23 anos, overall até 84) para a base. Até 2 por sócio.</summary>
    Task<string> DescerAsync(Guid academiaId, string? token, int playerId, CancellationToken ct);

    /// <summary>O sócio sobe um atleta da academia (não complemento) para o clube dele. Até 1 por sócio.</summary>
    Task<string> SubirAsync(Guid academiaId, string? token, int playerId, CancellationToken ct);

    /// <summary>Encerra uma cessão: o clube dela (ou o admin) devolve o jogador.</summary>
    Task<string> DevolverAsync(Guid cessaoId, string? token, bool admin, CancellationToken ct);

    Task<string> QuitarDividaAsync(Guid academiaId, string? token, bool admin, CancellationToken ct);

    // ── Admin ──────────────────────────────────────────────────────────────────
    Task<IReadOnlyList<AcademiaScoutRelatorioDto>> RelatoriosAsync(Guid academiaId, CancellationToken ct);

    /// <summary>Pendentes primeiro e as últimas decididas.</summary>
    Task<IReadOnlyList<AcademiaIndicacaoDto>> IndicacoesAsync(CancellationToken ct);

    /// <summary>Lota o atleta indicado na academia escolhida (precisa de vaga).</summary>
    Task<string> AprovarIndicacaoAsync(Guid indicacaoId, Guid academiaDestinoId, CancellationToken ct);
    Task RecusarIndicacaoAsync(Guid indicacaoId, string? resposta, CancellationToken ct);

    Task<AcademiaPremiacaoPreviaDto> PreviaPremiacaoAsync(int temporada, CancellationToken ct);

    /// <summary>Seleção da temporada da Liga de Base (calculada das notas; liga precisa estar encerrada para valer).</summary>
    Task<AcademiaSelecaoBaseDto> SelecaoDaBaseAsync(int temporada, CancellationToken ct);

    /// <summary>A da última Liga de Base encerrada (página pública). Nula se nenhuma acabou.</summary>
    Task<AcademiaSelecaoBaseDto?> UltimaSelecaoDaBaseAsync(CancellationToken ct);

    /// <summary>+5 PR por atleta de academia na seleção (uma vez por atleta e temporada). Também roda na premiação.</summary>
    Task<string> DarPrDaSelecaoAsync(int temporada, CancellationToken ct);

    /// <summary>
    /// 2 mi no caixa da campeã, PR de campeã (+10) e vice (+5), PR da seleção da temporada (+5 por atleta) e o scout
    /// extra da campeã na temporada seguinte. Uma vez.
    /// </summary>
    Task<string> PagarPremiacaoAsync(int temporada, CancellationToken ct);

    /// <summary>Perdoa a manutenção em aberto da academia (Art. 63, decisão da CBFV).</summary>
    Task PerdoarDividaAsync(Guid academiaId, string motivo, CancellationToken ct);

    /// <summary>
    /// Revenda autorizada (Art. 65): encerra a concessão e abre outra para o novo administrador (e parceiro) até o mesmo fim.
    /// O preço sai do caixa dos novos donos e vai aos antigos, pela contribuição de cada um.
    /// </summary>
    Task<string> TransferirConcessaoAsync(Guid concessaoId, Guid novoAdministradorId, Guid? novoParceiroId, int percentualAdministrador,
        decimal preco, CancellationToken ct);
}
