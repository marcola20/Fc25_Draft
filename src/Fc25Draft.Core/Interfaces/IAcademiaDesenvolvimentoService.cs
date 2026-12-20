using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.Interfaces;

/// <summary>CBFV Academy System, fase 2: departamentos, potencial dinâmico, PD da temporada e Pontos de Reputação.</summary>
public interface IAcademiaDesenvolvimentoService
{
    // ── Departamentos ──────────────────────────────────────────────────────────
    /// <param name="token">Token de quem vê: o administrador da concessão ativa pode comprar.</param>
    /// <param name="admin">Admin (página do admin): pode comprar por qualquer academia.</param>
    /// <param name="principal">Admin principal: vê o caixa.</param>
    Task<AcademiaDepartamentosDto?> DepartamentosAsync(Guid academiaId, string? token, bool admin, bool principal, CancellationToken ct);

    /// <summary>Compra/melhora um departamento: sai do caixa da academia; o que faltar, dos donos pela contribuição.</summary>
    Task<string> ComprarDepartamentoAsync(Guid academiaId, DepartamentoAcademia tipo, int nivel, string? token, bool admin, CancellationToken ct);

    /// <summary>Admin: tira o departamento (sem devolver dinheiro).</summary>
    Task RemoverDepartamentoAsync(Guid academiaId, DepartamentoAcademia tipo, CancellationToken ct);

    // ── Potencial (só admin) ───────────────────────────────────────────────────
    Task<IReadOnlyList<AcademiaPotencialDto>> PotenciaisAsync(Guid academiaId, CancellationToken ct);

    /// <summary>Correção do admin (Art. 37).</summary>
    Task AjustarPotencialAsync(int playerId, int potencial, CancellationToken ct);

    // ── PD da temporada (admin) ─────────────────────────────────────────────
    /// <summary>Conta de PD de cada atleta (rascunho recalculado até aplicar; depois, o que foi aplicado).</summary>
    Task<AcademiaPdPreviaDto> PreviaPdAsync(int temporada, CancellationToken ct);

    Task SalvarDistribuicaoAsync(Guid linhaId, IReadOnlyList<int> livres, int? atributoEspecial, DepartamentoAcademia? especial, CancellationToken ct);

    /// <summary>Preenche com a sugestão quem ainda não tem distribuição completa. Retorna quantos preencheu.</summary>
    Task<int> SugerirAsync(int temporada, bool refazerTodas, CancellationToken ct);

    /// <summary>Aplica os PD nos atributos (EvolucaoPes para o Editor PES) e atualiza o potencial. Uma vez por temporada.</summary>
    Task<string> AplicarPdAsync(int temporada, CancellationToken ct);

    /// <summary>Admin: marca (ou tira, com nulo) o fim do prazo dos donos. Reabrir desfaz o que foi juntado no fim do prazo.</summary>
    Task<string> MarcarPrazoPdAsync(int temporada, DateTime? fechaEmUtc, CancellationToken ct);

    // ── PD da temporada (donos da academia) ────────────────────────────────────
    /// <summary>Aba "PD da temporada" da Minha Academia. Nulo se quem vê não é dono (nem admin) ou a academia não tem dono.</summary>
    Task<AcademiaPdDonosDto?> PdDosDonosAsync(Guid academiaId, string? token, bool admin, CancellationToken ct);

    /// <summary>Dono salva a distribuição de um atleta (na dupla vira proposta para o outro confirmar).</summary>
    Task<string> SalvarPdDosDonosAsync(Guid academiaId, string? token, Guid linhaId, IReadOnlyList<int> livres, int? atributoEspecial,
        DepartamentoAcademia? especial, CancellationToken ct);

    /// <summary>Confirma o que o outro sócio propôs (um atleta ou, com nulo, todos).</summary>
    Task<string> ConfirmarPdDosDonosAsync(Guid academiaId, string? token, Guid? linhaId, CancellationToken ct);

    /// <summary>Preenche com a sugestão (um atleta ou, com nulo, os que ainda não têm escolha).</summary>
    Task<string> SugestaoParaDonosAsync(Guid academiaId, string? token, Guid? linhaId, CancellationToken ct);

    // ── Reputação ──────────────────────────────────────────────────────────────
    Task<IReadOnlyList<AcademiaReputacaoDto>> ReputacaoAsync(int temporada, CancellationToken ct);

    Task<IReadOnlyList<AcademiaReputacaoTotalDto>> ReputacaoTotaisAsync(int temporada, CancellationToken ct);

    /// <summary>Admin: PR à mão (campeã, vice, seleção da temporada, ajuste). O PR vai ao administrador da academia.</summary>
    Task DarReputacaoAsync(int temporada, Guid academiaId, string tipo, int? playerId, int? pontos, string? descricao, CancellationToken ct);

    Task RemoverReputacaoAsync(Guid id, CancellationToken ct);

    /// <summary>Procura atletas formados em academia que chegaram a overall 80/85 e ainda não deram PR. Retorna quantos PR deu.</summary>
    Task<int> ApurarMarcosDeOverallAsync(CancellationToken ct);
}
