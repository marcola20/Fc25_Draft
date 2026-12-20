using System.Globalization;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Dinheiro que entra nas academias quando um atleta sai (draft, leilão) e na 1ª transferência entre clubes.
/// Usa o DbContext de quem chama e NÃO salva: entra no mesmo SaveChanges (e transação) da operação.
/// </summary>
public static class AcademiaReceitas
{
    public const string OrigemDraft = "DRAFT";
    public const string OrigemLeilao = "LEILAO";
    public const string OrigemTransferencia = "TRANSFERENCIA";
    public const string OrigemConcessao = "CONCESSAO";
    public const string OrigemManutencao = "MANUTENCAO";
    public const string OrigemImposto = "IMPOSTO";
    public const string OrigemAjuste = "AJUSTE";
    public const string OrigemDepartamento = "DEPARTAMENTO";
    public const string OrigemPremio = "PREMIO";
    public const string OrigemCompraFacilitada = "COMPRA";
    public const string OrigemProposta = "PROPOSTA";

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    internal static string Mi(decimal v) => v.ToString("C0", Br);

    /// <summary>Lança no extrato da academia e mexe no saldo (academia rastreada). Não salva.</summary>
    internal static void Movimentar(DraftDbContext db, Academia academia, decimal valor, string origem, string descricao,
        DateTime agoraUtc, int? temporada, int? playerId = null, Guid? teamId = null)
    {
        valor = decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
        if (valor == 0m) return;
        academia.Saldo = decimal.Round(academia.Saldo + valor, 2, MidpointRounding.AwayFromZero);
        db.AcademiaMovimentos.Add(new AcademiaMovimento
        {
            MovimentoId = Guid.NewGuid(),
            AcademiaId = academia.AcademiaId,
            DataUtc = agoraUtc,
            Valor = valor,
            Origem = origem,
            Descricao = descricao.Length > 256 ? descricao[..253] + "..." : descricao,
            Temporada = temporada,
            PlayerId = playerId,
            TeamId = teamId
        });
    }

    /// <summary>Valor do jogador no site (o mesmo do PricingService, sem a variação por participação).</summary>
    internal static decimal ValorNoSite(DraftDbContext db, Player p)
    {
        if (p.Age is not int idade || idade <= 0 || p.Overall <= 0) return 0m;
        try
        {
            return new PricingService(db).Calculate(MarketWeightResolver.GetByPositionId(p.PositionId), p.Overall, idade).BasePrice;
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException)
        {
            return 0m;
        }
    }

    /// <summary>
    /// Clubes que administram a academia em que o atleta está agora (sem complemento, sem egresso, concessão ativa);
    /// vazio se não está em academia. Esses clubes têm prioridade no leilão dele: podem igualar o maior lance.
    /// </summary>
    public static async Task<IReadOnlyList<Guid>> DonosDaAcademiaDoAtletaAsync(DraftDbContext db, int playerId, CancellationToken ct)
    {
        var academiaId = await db.AcademiaVinculos.Where(v => v.PlayerId == playerId && !v.Complemento && v.SaidaEm == null)
            .Select(v => (Guid?)v.AcademiaId).FirstOrDefaultAsync(ct);
        if (academiaId is not Guid id) return Array.Empty<Guid>();
        if (await db.AcademiaEgressos.AnyAsync(e => e.PlayerId == playerId, ct)) return Array.Empty<Guid>();
        if (await TemporadaAsync(db, ct) is not int t) return Array.Empty<Guid>();
        var c = await ConcessaoAtivaAsync(db, id, t, ct);
        if (c is null) return Array.Empty<Guid>();
        return c.ParceiroId is Guid p ? new[] { c.AdministradorId, p } : new[] { c.AdministradorId };
    }

    internal static async Task<int?> TemporadaAsync(DraftDbContext db, CancellationToken ct) =>
        (await ComissaoService.TemporadaAtualAsync(db, HorarioDeBrasilia.Agora(TimeProvider.System), ct)).Temporada;

    /// <summary>Passagens do jogador por academias (sem os vínculos de complemento).</summary>
    internal static async Task<List<AcademiaVinculo>> PassagensAsync(DraftDbContext db, int playerId, CancellationToken ct) =>
        await db.AcademiaVinculos.Where(v => v.PlayerId == playerId && !v.Complemento).ToListAsync(ct);

    /// <summary>Credita <paramref name="valor"/> nas academias de formação, divididas pelo tempo em cada uma.</summary>
    private static async Task CreditarFormacaoAsync(DraftDbContext db, List<AcademiaVinculo> passagens, decimal valor, string origem,
        string descricao, DateTime agoraUtc, int? temporada, int playerId, Guid? teamId, CancellationToken ct)
    {
        var partes = AcademiasRegras.DividirPelaFormacao(valor,
            passagens.Select(v => new AcademiasRegras.Passagem(v.AcademiaId, v.EntradaEm, v.SaidaEm)).ToList(), agoraUtc);
        var ids = partes.Select(p => p.AcademiaId).ToList();
        var academias = await db.Academias.Where(a => ids.Contains(a.AcademiaId)).ToDictionaryAsync(a => a.AcademiaId, ct);
        foreach (var (academiaId, parte) in partes)
        {
            if (!academias.TryGetValue(academiaId, out var academia)) continue;
            var texto = partes.Count > 1 ? $"{descricao} — parte da formação: {Mi(parte)} de {Mi(valor)}" : descricao;
            Movimentar(db, academia, parte, origem, texto, agoraUtc, temporada, playerId, teamId);
        }
    }

    internal static void RegistrarSaida(DraftDbContext db, List<AcademiaVinculo> passagens, Player player, string via, Guid teamId,
        decimal valorBase, DateTime agoraUtc, int? temporada)
    {
        foreach (var v in passagens.Where(v => v.SaidaEm is null))
        {
            v.SaidaEm = agoraUtc;
            v.MotivoSaida = via;
        }
        db.AcademiaEgressos.Add(new AcademiaEgresso
        {
            EgressoId = Guid.NewGuid(),
            PlayerId = player.PlayerId,
            Via = via,
            TeamId = teamId,
            Temporada = temporada,
            SaiuEm = agoraUtc,
            ValorBase = valorBase
        });
    }

    /// <summary>
    /// Draft: o atleta de academia escolhido sai para o clube; a LIGA paga 15% do valor dele no site ao caixa da academia
    /// em que ele está na data do draft (Art. 23). O clube não paga nada. Complemento e jogador sem academia: nada acontece.
    /// </summary>
    public static async Task SaidaPeloDraftAsync(DraftDbContext db, Player player, Guid teamId, string teamName, DateTime agoraUtc, CancellationToken ct)
    {
        var passagens = await PassagensAsync(db, player.PlayerId, ct);
        if (!passagens.Any(v => v.SaidaEm is null)) return;
        if (await db.AcademiaEgressos.AnyAsync(e => e.PlayerId == player.PlayerId, ct)) return;

        var temporada = await TemporadaAsync(db, ct);
        var valor = ValorNoSite(db, player);
        var receita = decimal.Round(valor * AcademiasRegras.PercentualDraft, 2, MidpointRounding.AwayFromZero);
        var atual = passagens.First(v => v.SaidaEm is null);
        await CreditarFormacaoAsync(db, [atual], receita, OrigemDraft,
            $"Draft: {player.Name} escolhido pelo {teamName} — a liga paga {AcademiasRegras.PercentualDraft:P0} de {Mi(valor)}".Replace(" %", "%"),
            agoraUtc, temporada, player.PlayerId, teamId, ct);
        RegistrarSaida(db, passagens, player, OrigemDraft, teamId, valor, agoraUtc, temporada);
        await AcademiaReputacoes.SaidaAsync(db, player, atual.AcademiaId, teamId, teamName, null, temporada, agoraUtc, ct);
    }

    /// <summary>
    /// Leilão de atleta de academia (leilão normal ou compra imediata): do valor pago, 50% vai ao caixa da academia atual e 50%
    /// aos clubes donos da academia em que ele estava (solo: tudo ao administrador; dupla: metade para cada).
    /// Sem concessão ativa, a parte dos clubes não é paga a ninguém (sai da economia, como antes).
    /// Dono que compra o próprio atleta não recebe nada de volta: na dupla, a parte dos clubes vai toda ao outro;
    /// sozinho, ela não é paga a ninguém.
    /// </summary>
    public static async Task SaidaPeloLeilaoAsync(DraftDbContext db, Player player, Guid compradorId, string compradorNome, decimal valorPago,
        DateTime agoraUtc, CancellationToken ct)
    {
        var passagens = await PassagensAsync(db, player.PlayerId, ct);
        var atual = passagens.FirstOrDefault(v => v.SaidaEm is null);
        if (atual is null) return;
        if (await db.AcademiaEgressos.AnyAsync(e => e.PlayerId == player.PlayerId, ct)) return;

        var temporada = await TemporadaAsync(db, ct);
        var paraAcademia = decimal.Round(valorPago * AcademiasRegras.PercentualLeilaoAcademia, 2, MidpointRounding.AwayFromZero);
        var paraClubes = valorPago - paraAcademia;
        await CreditarFormacaoAsync(db, [atual], paraAcademia, OrigemLeilao,
            $"Leilão: {player.Name} arrematado pelo {compradorNome} por {Mi(valorPago)} (50% para a academia)",
            agoraUtc, temporada, player.PlayerId, compradorId, ct);

        var concessao = temporada is int t ? await ConcessaoAtivaAsync(db, atual.AcademiaId, t, ct) : null;
        if (concessao is not null && paraClubes > 0)
        {
            var academiaNome = await db.Academias.Where(a => a.AcademiaId == atual.AcademiaId).Select(a => a.Nome).FirstAsync(ct);
            var metade = decimal.Round(paraClubes / 2, 2, MidpointRounding.AwayFromZero);
            var donos = concessao.ParceiroId is Guid parceiroId
                ? new List<(Guid, decimal)> { (concessao.AdministradorId, metade), (parceiroId, paraClubes - metade) }
                : new List<(Guid, decimal)> { (concessao.AdministradorId, paraClubes) };
            if (donos.Any(d => d.Item1 == compradorId))
                donos = donos.Where(d => d.Item1 != compradorId).Select(d => (d.Item1, paraClubes)).ToList();

            foreach (var (teamId, parte) in donos.Where(d => d.Item2 > 0))
            {
                var time = await db.Teams.FirstAsync(x => x.TeamId == teamId, ct);
                time.Budget = decimal.Round(time.Budget + parte, 2, MidpointRounding.AwayFromZero);
                ExtratoCaixa.Lancar(db, teamId, parte, ExtratoCaixa.AcademiaLeilao,
                    $"Academia {academiaNome}: {player.Name} vendido em leilão ao {compradorNome} por {Mi(valorPago)}", agoraUtc);
                AvisosDoTime.Criar(db, teamId, AvisosDoTime.Academia,
                    $"{player.Name}, da academia {academiaNome}, saiu no leilão por {Mi(valorPago)}: {Mi(parte)} para o seu caixa.",
                    "/academias", agoraUtc);
            }
        }

        RegistrarSaida(db, passagens, player, OrigemLeilao, compradorId, valorPago, agoraUtc, temporada);
        await AcademiaReputacoes.SaidaAsync(db, player, atual.AcademiaId, compradorId, compradorNome, valorPago, temporada, agoraUtc, ct);
    }

    /// <summary>A concessão que vale na temporada (não encerrada e dentro do período).</summary>
    internal static Task<AcademiaConcessao?> ConcessaoAtivaAsync(DraftDbContext db, Guid academiaId, int temporada, CancellationToken ct) =>
        db.AcademiaConcessoes
            .Where(c => c.AcademiaId == academiaId && c.EncerradaEm == null && c.TemporadaInicio <= temporada && c.TemporadaFim >= temporada)
            .OrderByDescending(c => c.CriadaEm)
            .FirstOrDefaultAsync(ct);

    /// <summary>Um jogador que muda de clube: <paramref name="De"/> entrega, <paramref name="Para"/> recebe.</summary>
    public sealed record Movimento(Player Jogador, Team De, Team Para);

    /// <summary>
    /// 1ª transferência entre clubes de quem saiu de academia: 10% para a(s) academia(s) de formação.
    /// Venda (jogadores de um lado só, dinheiro do outro): sai do vendedor, sobre o valor pago (rateado pelo valor no site
    /// se forem vários). Troca (com ou sem dinheiro): quem RECEBE o jogador paga 10% do valor dele no site.
    /// Empréstimo não passa por aqui. Os times precisam estar rastreados (o saldo já com o dinheiro do negócio).
    /// </summary>
    public static async Task PrimeiraTransferenciaAsync(DraftDbContext db, IReadOnlyList<Movimento> movimentos, decimal dinheiro,
        Guid? pagadorId, DateTime agoraUtc, CancellationToken ct)
    {
        if (movimentos.Count == 0) return;
        // Compra facilitada: o comprador que passa o jogador adiante antes das metas paga a multa na hora.
        foreach (var m in movimentos)
            await AcademiaNegocios.SaiuDoCompradorAsync(db, m.Jogador.PlayerId, m.De.TeamId, $"foi para o {m.Para.TeamName}", agoraUtc, ct);
        var ids = movimentos.Select(m => m.Jogador.PlayerId).ToList();
        var formados = await db.AcademiaEgressos.Where(e => ids.Contains(e.PlayerId)).ToListAsync(ct);
        if (formados.Count == 0) return;
        var pendentes = formados.Where(e => e.PrimeiraTransferenciaEm == null).ToList();

        var temporada = await TemporadaAsync(db, ct);
        var entregadores = movimentos.Select(m => m.De.TeamId).Distinct().ToList();
        // Venda: só um lado entrega jogadores e é o outro que paga.
        var venda = dinheiro > 0 && pagadorId is Guid pagador && entregadores.Count == 1 && entregadores[0] != pagador;
        var valoresNoSite = movimentos.ToDictionary(m => m.Jogador.PlayerId, m => ValorNoSite(db, m.Jogador));
        var somaNoSite = valoresNoSite.Values.Sum();
        decimal ValorDaVenda(Movimento m) => movimentos.Count == 1 || somaNoSite <= 0
            ? dinheiro / movimentos.Count
            : dinheiro * valoresNoSite[m.Jogador.PlayerId] / somaNoSite;

        // PR: atleta formado em academia negociado por mais de 30 mi (qualquer venda, uma vez por atleta).
        if (venda)
            foreach (var e in formados)
            {
                var m = movimentos.First(x => x.Jogador.PlayerId == e.PlayerId);
                await AcademiaReputacoes.NegociacaoAsync(db, m.Jogador, m.Para.TeamName, ValorDaVenda(m), temporada, agoraUtc, ct);
            }
        if (pendentes.Count == 0) return;

        foreach (var egresso in pendentes)
        {
            var m = movimentos.First(x => x.Jogador.PlayerId == egresso.PlayerId);
            decimal baseCalculo;
            Team quemPaga;
            string como;
            if (venda)
            {
                baseCalculo = ValorDaVenda(m);
                quemPaga = m.De;
                como = $"venda ao {m.Para.TeamName} por {Mi(decimal.Round(baseCalculo, 0))}";
            }
            else
            {
                baseCalculo = valoresNoSite[m.Jogador.PlayerId];
                quemPaga = m.Para;
                como = $"troca: o {m.Para.TeamName} recebe e paga sobre o valor no site ({Mi(baseCalculo)})";
            }

            var valor = decimal.Round(baseCalculo * AcademiasRegras.PercentualPrimeiraTransferencia, 2, MidpointRounding.AwayFromZero);
            egresso.PrimeiraTransferenciaEm = agoraUtc;
            egresso.PrimeiraTransferenciaValor = valor;
            if (valor <= 0) continue;

            if (!venda && quemPaga.Budget - quemPaga.BudgetBlocked < valor)
                throw new InvalidOperationException(
                    $"Saldo insuficiente no {quemPaga.TeamName} para a compensação de formação de {m.Jogador.Name} ({Mi(valor)}: 10% do valor no site).");

            quemPaga.Budget = decimal.Round(quemPaga.Budget - valor, 2, MidpointRounding.AwayFromZero);
            var descricao = $"Compensação de formação (10%) de {m.Jogador.Name}: 1ª transferência entre clubes, {como}";
            ExtratoCaixa.Lancar(db, quemPaga.TeamId, -valor, ExtratoCaixa.AcademiaTransferencia, descricao, agoraUtc);
            var passagens = await PassagensAsync(db, m.Jogador.PlayerId, ct);
            await CreditarFormacaoAsync(db, passagens, valor, OrigemTransferencia, descricao, agoraUtc, temporada,
                m.Jogador.PlayerId, quemPaga.TeamId, ct);
        }
    }
}
