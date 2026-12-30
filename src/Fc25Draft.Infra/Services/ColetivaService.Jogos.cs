using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

// Do jogo encerrado às perguntas: junta placar, gols, notas, tabela, diretoria e próximo jogo de cada lado.
public partial class ColetivaService
{
    /// <summary>Jogo que acabou há mais tempo que isto (resultado lançado bem depois) não abre coletiva.</summary>
    private static readonly TimeSpan JogoRecente = TimeSpan.FromDays(2);

    private const int SorteiosDaChance = 2_000;

    public async Task<int> ProcessarAsync(CancellationToken ct)
    {
        var cfg = await ConfigAsync(ct);
        await DesfazerCorrigidasAsync(ct);
        var abertas = cfg.Ativa ? await AbrirAsync(cfg, ct) : 0;
        await ApurarAsync(ct);
        return abertas;
    }

    /// <summary>Resultado corrigido ou jogo reaberto antes da resposta: as perguntas falavam de outro placar.</summary>
    private Task<int> DesfazerCorrigidasAsync(CancellationToken ct)
    {
        var agora = Agora;
        return _db.Coletivas
            .Where(c => c.RespondidaEm == null && c.FechaEm > agora
                        && (c.Partida.Status != PartidaStatus.Encerrada || c.Partida.IsWO
                            || (c.TimeId == c.Partida.TimeCasaId
                                ? c.GolsPro != c.Partida.GolsCasa || c.GolsContra != c.Partida.GolsFora
                                : c.GolsPro != c.Partida.GolsFora || c.GolsContra != c.Partida.GolsCasa)))
            .ExecuteDeleteAsync(ct);
    }

    private sealed record Jogo(
        Guid PartidaId, Guid RodadaId, Guid LigaId, int? Temporada, TipoCompetition Tipo, Divisao? Divisao, LigaStatus Status, int Numero, bool Desempate,
        Guid CasaId, Guid ForaId, string Casa, string Fora, int GolsCasa, int GolsFora, Guid? PenaltisVencedorId, DateTime Fim, FaseKnockout? Fase);

    private async Task<int> AbrirAsync(ColetivaConfig cfg, CancellationToken ct)
    {
        var agora = Agora;
        var desde = agora - JogoRecente > cfg.Desde ? agora - JogoRecente : cfg.Desde;
        var ate = agora.AddMinutes(-Coletivas.MinutosDepoisDoJogo);

        // Só quem tem gente para responder: clube sem técnico nem auxiliar não é chamado.
        var jogos = await _db.LigaPartidas.AsNoTracking().SemBase()
            .Where(p => p.Status == PartidaStatus.Encerrada && !p.IsWO && p.EncerradaEm > desde && p.EncerradaEm <= ate
                        && (_db.TreinadorPassagens.Any(t => t.Ate == null && t.Treinador.Ativo && t.TimeId == p.TimeCasaId
                                                            && !_db.Coletivas.Any(c => c.PartidaId == p.PartidaId && c.TimeId == p.TimeCasaId))
                            || _db.TreinadorPassagens.Any(t => t.Ate == null && t.Treinador.Ativo && t.TimeId == p.TimeForaId
                                                               && !_db.Coletivas.Any(c => c.PartidaId == p.PartidaId && c.TimeId == p.TimeForaId))))
            .OrderBy(p => p.EncerradaEm)
            .Select(p => new Jogo(p.PartidaId, p.RodadaId, p.Rodada.LigaId, p.Rodada.Liga.Temporada, p.Rodada.Liga.Tipo, p.Rodada.Liga.Divisao,
                p.Rodada.Liga.Status, p.Rodada.Numero, p.Rodada.Desempate, p.TimeCasaId, p.TimeForaId, p.TimeCasa.TeamName, p.TimeFora.TeamName,
                p.GolsCasa, p.GolsFora, p.TemPenaltis ? p.PenaltisVencedorId : null, p.EncerradaEm!.Value,
                _db.LigaKnockoutJogos.Where(k => k.PartidaId == p.PartidaId).Select(k => (FaseKnockout?)k.Fase).FirstOrDefault()))
            .ToListAsync(ct);
        if (jogos.Count == 0) return 0;

        var banco = await _db.ColetivaPerguntas.AsNoTracking().Where(p => p.Ativa).ToListAsync(ct);
        var dados = await CarregarAsync(jogos, ct);
        var partidaIds = jogos.Select(j => j.PartidaId).ToList();
        var jaAbertas = (await _db.Coletivas.AsNoTracking().Where(c => partidaIds.Contains(c.PartidaId))
                .Select(c => new { c.PartidaId, c.TimeId }).ToListAsync(ct))
            .Select(c => (c.PartidaId, c.TimeId)).ToHashSet();

        var abertas = 0;
        foreach (var j in jogos)
        {
            foreach (var timeId in new[] { j.CasaId, j.ForaId })
            {
                if (jaAbertas.Contains((j.PartidaId, timeId)) || !dados.ComGente.Contains(timeId)) continue;

                var input = dados.Input(j, timeId);
                var usadas = await _db.ColetivaItens.AsNoTracking()
                    .Where(i => i.Coletiva.TimeId == timeId && i.PerguntaId != null)
                    .OrderByDescending(i => i.Coletiva.CriadaEm).Select(i => i.PerguntaId!.Value).Take(60).ToListAsync(ct);
                var perguntas = Coletivas.Montar(input, banco, usadas, HashCode.Combine(j.PartidaId, timeId));
                if (perguntas.Count == 0) continue;

                var fecha = agora.AddHours(cfg.HorasParaResponder);
                _db.Coletivas.Add(new Coletiva
                {
                    ColetivaId = Guid.NewGuid(), PartidaId = j.PartidaId, TimeId = timeId,
                    GolsPro = input.GolsPro, GolsContra = input.GolsContra,
                    TecnicoId = dados.Tecnicos.TryGetValue(timeId, out var tecnico) ? tecnico : null,
                    CriadaEm = agora, FechaEm = fecha,
                    Itens = perguntas.Select((p, i) => new ColetivaItem
                    {
                        ItemId = Guid.NewGuid(), Ordem = i, PerguntaId = p.PerguntaId, Situacao = p.Situacao,
                        Pergunta = p.Texto, Opcoes = p.Respostas.ToArray()
                    }).ToList()
                });
                var prazo = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(fecha, DateTimeKind.Utc), HorarioDeBrasilia.Fuso);
                AvisosDoTime.Criar(_db, timeId, AvisosDoTime.Coletiva,
                    $"🎙️ A imprensa quer falar do {input.GolsPro} x {input.GolsContra} contra o {input.Rival}. Responda até {prazo:dd/MM} às {prazo:HH:mm}"
                    + (cfg.Moral > 0 ? $" e ganhe +{cfg.Moral} de confiança da diretoria." : "."),
                    "/coletiva", agora);

                // Uma por vez: se duas checagens rodarem juntas, o índice único barra a repetida (e o aviso dela) sem perder as outras.
                try
                {
                    await _db.SaveChangesAsync(ct);
                    abertas++;
                }
                catch (DbUpdateException) when (_db.Coletivas.AsNoTracking().Any(c => c.PartidaId == j.PartidaId && c.TimeId == timeId))
                {
                }
                _db.ChangeTracker.Clear();
            }
        }

        return abertas;
    }

    // ── Dados ────────────────────────────────────────────────────────────────

    private sealed class Dados
    {
        public required HashSet<Guid> ComGente;
        public required Dictionary<Guid, Guid> Tecnicos;
        public required Func<Jogo, Guid, ColetivaJogoInput> Input;
    }

    private sealed record LinhaDaTabela(Guid LigaId, Guid TimeId, string Nome, int Posicao, int Pontos, int Jogos, int Vitorias, int Saldo);

    private async Task<Dados> CarregarAsync(List<Jogo> jogos, CancellationToken ct)
    {
        var partidaIds = jogos.Select(j => j.PartidaId).ToList();
        var timeIds = jogos.SelectMany(j => new[] { j.CasaId, j.ForaId }).Distinct().ToList();
        var temporadas = jogos.Select(j => j.Temporada).OfType<int>().Distinct().ToList();

        var passagens = await _db.TreinadorPassagens.AsNoTracking()
            .Where(p => p.Ate == null && p.Treinador.Ativo)
            .Select(p => new { p.TimeId, p.TreinadorId, p.Papel, p.Desde }).ToListAsync(ct);
        var tecnicos = passagens.Where(p => p.Papel == PapelTreinador.Treinador)
            .GroupBy(p => p.TimeId).ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Desde).First().TreinadorId);
        var pessoas = await PessoasAsync(tecnicos.Values.Select(t => (Guid?)t), ct);
        string? NomeDoTecnico(Guid? timeId) =>
            timeId is Guid id && tecnicos.TryGetValue(id, out var t) && pessoas.TryGetValue(t, out var p) ? p.NomeCurto : null;

        var eventos = await _db.LigaEventos.AsNoTracking()
            .Where(e => partidaIds.Contains(e.PartidaId) && (e.Tipo == TipoEvento.Gol || e.Tipo == TipoEvento.GolContra || e.Tipo == TipoEvento.CartaoVermelho))
            .Select(e => new { e.PartidaId, e.Tipo, e.TimeId, e.JogadorId, e.Jogador.Name, e.Jogador.Age, e.Minuto })
            .ToListAsync(ct);
        var notas = await _db.LigaNotasJogadores.AsNoTracking()
            .Where(n => partidaIds.Contains(n.PartidaId))
            .Select(n => new { n.PartidaId, n.TimeId, n.JogadorId, n.Jogador.Name, n.Jogador.Age, n.Nota, n.MelhorEmCampo })
            .ToListAsync(ct);

        // Reforço = comprado desde que a temporada foi montada.
        var inicioDaTemporada = (await _db.Ligas.AsNoTracking().Where(l => l.Temporada != null && temporadas.Contains(l.Temporada.Value))
                .GroupBy(l => l.Temporada!.Value).Select(g => new { g.Key, Inicio = g.Min(l => l.CriadoEm) }).ToListAsync(ct))
            .ToDictionary(x => x.Key, x => x.Inicio);
        var compras = await _db.TransferHistories.AsNoTracking()
            .Where(t => t.ToTeamId != null && timeIds.Contains(t.ToTeamId.Value) && t.Amount >= Coletivas.ValorDeReforco
                        && (t.Type == TransferType.MarketAuction || t.Type == TransferType.TeamSale || t.Type == TransferType.LoanPurchase))
            .Select(t => new { t.PlayerId, TimeId = t.ToTeamId!.Value, Valor = t.Amount!.Value, t.PerformedAtUtc })
            .ToListAsync(ct);

        // Resultados e próximo jogo dos times na temporada.
        var daTemporada = await _db.LigaPartidas.AsNoTracking().SemBase()
            .Where(p => p.Rodada.Liga.Temporada != null && temporadas.Contains(p.Rodada.Liga.Temporada.Value))
            .Select(p => new
            {
                p.PartidaId, p.TimeCasaId, p.TimeForaId, p.GolsCasa, p.GolsFora, p.Status, p.IsWO, p.EncerradaEm, p.Rodada.LigaId,
                p.Rodada.Liga.Temporada, p.Rodada.Numero, p.Rodada.Desempate, Quando = p.DataHora ?? p.Rodada.DataHora
            })
            .ToListAsync(ct);
        var nomes = await _db.Teams.AsNoTracking().ToDictionaryAsync(t => t.TeamId, t => t.TeamName, ct);

        var ligas = await _db.Ligas.AsNoTracking().SemBase()
            .Where(l => l.Temporada != null && temporadas.Contains(l.Temporada.Value))
            .Select(l => new { l.LigaId, l.Temporada, l.Tipo, l.Divisao, l.VagasDiretas, l.VagasPlayoff }).ToListAsync(ct);
        var ligaIds = ligas.Select(l => l.LigaId).ToList();
        var tabelas = (await _db.LigaClassificacoes.AsNoTracking()
                .Where(c => ligaIds.Contains(c.LigaId) && c.Grupo == null)
                .Select(c => new LinhaDaTabela(c.LigaId, c.TimeId, c.Time.TeamName, c.Posicao, c.Pontos, c.Jogos, c.Vitorias, c.GolsPro - c.GolsContra))
                .ToListAsync(ct))
            .GroupBy(c => c.LigaId).ToDictionary(g => g.Key, g => g.OrderBy(c => c.Posicao).ToList());

        // A conta da reta final, uma vez por liga.
        var retas = new Dictionary<Guid, RetaFinalResultado>();
        foreach (var ligaId in jogos.Where(j => j.Tipo == TipoCompetition.Liga).Select(j => j.LigaId).Distinct())
        {
            if (!tabelas.TryGetValue(ligaId, out var tabela)) continue;
            var liga = ligas.First(l => l.LigaId == ligaId);
            var restantes = daTemporada
                .Where(p => p.LigaId == ligaId && p.Numero > 0 && !p.Desempate && p.Status != PartidaStatus.Encerrada)
                .Select(p => new RetaFinalJogo(p.TimeCasaId, p.TimeForaId)).ToList();
            retas[ligaId] = CalculadoraRetaFinal.Calcular(
                tabela.Select(c => new RetaFinalTime(c.TimeId, c.Nome, c.Pontos, c.Jogos, c.Vitorias, c.Saldo)).ToList(), restantes,
                CalculadoraRetaFinal.Objetivos(LigaRegraZonas.De(liga.Tipo, liga.Divisao, liga.VagasDiretas, liga.VagasPlayoff), tabela.Count),
                SorteiosDaChance);
        }

        // Diretoria: confiança, ultimato e meta de cada time.
        var diretoria = new Dictionary<(int Temporada, Guid TimeId), Core.DTOs.DiretoriaTimeDto>();
        foreach (var t in temporadas)
            if (await _diretoria.GetPainelAsync(t, ct) is { } painel)
                foreach (var time in painel.Times) diretoria[(t, time.TimeId)] = time;

        // Onde cada um está na régua única (Série A e depois a B): metade a posição esperada, metade a tabela.
        double? NaRegua(int? temporada, Guid timeId)
        {
            if (temporada is not int t || !diretoria.TryGetValue((t, timeId), out var d)) return null;
            if (d.Metas.FirstOrDefault(m => m.Tipo == TipoCompetition.Liga) is not { Divisao: { } divisao, PosicaoEsperada: { } esperada } meta) return null;
            var linha = tabelas.GetValueOrDefault(meta.LigaId)?.FirstOrDefault(c => c.TimeId == timeId);
            var timesNaA = ligas.Where(l => l.Temporada == t && l.Divisao == Divisao.SerieA).Sum(l => tabelas.GetValueOrDefault(l.LigaId)?.Count ?? 0);
            var posicao = linha is { Jogos: > 0 } ? (esperada + linha.Posicao) / 2.0 : esperada;
            return Diretoria.NaRegua(divisao, posicao, timesNaA);
        }

        var proximos = new Dictionary<Guid, (Guid PartidaId, Guid RivalId, Guid LigaId)>();
        foreach (var timeId in timeIds)
            if (daTemporada.Where(p => p.Status == PartidaStatus.Agendada && p.Quando != null && (p.TimeCasaId == timeId || p.TimeForaId == timeId))
                    .MinBy(p => p.Quando) is { } p)
                proximos[timeId] = (p.PartidaId, p.TimeCasaId == timeId ? p.TimeForaId : p.TimeCasaId, p.LigaId);
        var classicos = await _classicos.DasPartidasAsync(partidaIds.Concat(proximos.Values.Select(p => p.PartidaId)).Distinct().ToList(), ct);

        ColetivaJogoInput Input(Jogo j, Guid timeId)
        {
            var emCasa = timeId == j.CasaId;
            var rivalId = emCasa ? j.ForaId : j.CasaId;
            var (pro, contra) = emCasa ? (j.GolsCasa, j.GolsFora) : (j.GolsFora, j.GolsCasa);

            var inicio = j.Temporada is int ano && inicioDaTemporada.TryGetValue(ano, out var i) ? i : j.Fim.AddMonths(-3);
            decimal? Pago(int jogadorId) => compras
                .Where(c => c.PlayerId == jogadorId && c.TimeId == timeId && c.PerformedAtUtc >= inicio)
                .OrderByDescending(c => c.PerformedAtUtc).Select(c => (decimal?)c.Valor).FirstOrDefault();

            // Gol contra é anotado para o time que se beneficiou: não conta como gol do jogador.
            var gols = eventos.Where(e => e.PartidaId == j.PartidaId && e.Tipo != TipoEvento.CartaoVermelho).ToList();
            var meusGols = gols.Where(e => e.TimeId == timeId && e.Tipo == TipoEvento.Gol).GroupBy(e => e.JogadorId).ToDictionary(g => g.Key, g => g.Count());
            var expulsos = eventos.Where(e => e.PartidaId == j.PartidaId && e.Tipo == TipoEvento.CartaoVermelho && e.TimeId == timeId).ToList();
            var minhasNotas = notas.Where(n => n.PartidaId == j.PartidaId && n.TimeId == timeId).ToDictionary(n => n.JogadorId);
            var jogadores = minhasNotas.Values.Select(n => (n.JogadorId, n.Name, n.Age))
                .Concat(gols.Where(e => e.TimeId == timeId && e.Tipo == TipoEvento.Gol).Select(e => (e.JogadorId, e.Name, e.Age)))
                .Concat(expulsos.Select(e => (e.JogadorId, e.Name, e.Age)))
                .DistinctBy(x => x.JogadorId)
                .Select(x => new ColetivaJogadorInput(x.JogadorId, x.Name, x.Age,
                    minhasNotas.TryGetValue(x.JogadorId, out var n) ? (double)n.Nota : null,
                    meusGols.GetValueOrDefault(x.JogadorId), expulsos.Any(e => e.JogadorId == x.JogadorId), n?.MelhorEmCampo ?? false, Pago(x.JogadorId)))
                .ToList();

            var sequencia = daTemporada
                .Where(p => p.Temporada == j.Temporada && p.Status == PartidaStatus.Encerrada && !p.IsWO && p.EncerradaEm != null && p.EncerradaEm <= j.Fim
                            && (p.TimeCasaId == timeId || p.TimeForaId == timeId))
                .OrderByDescending(p => p.EncerradaEm)
                .Select(p => p.TimeCasaId == timeId ? p.GolsCasa - p.GolsFora : p.GolsFora - p.GolsCasa)
                .Select(s => s > 0 ? 3 : s == 0 ? 1 : 0)
                .ToList();

            var daLiga = diretoria.GetValueOrDefault((j.Temporada ?? 0, timeId));
            var linha = tabelas.GetValueOrDefault(j.LigaId)?.FirstOrDefault(c => c.TimeId == timeId);

            // Tabela só em rodada de pontos corridos: jogo de desempate, final e playoff não falam de título na tabela.
            ColetivaTabelaInput? tabela = null;
            if (j is { Tipo: TipoCompetition.Liga, Numero: > 0, Desempate: false, Fase: null } && linha is not null && retas.TryGetValue(j.LigaId, out var reta))
            {
                var liga = ligas.First(l => l.LigaId == j.LigaId);
                var regra = LigaRegraZonas.De(liga.Tipo, liga.Divisao, liga.VagasDiretas, liga.VagasPlayoff);
                var minha = reta.Linhas.First(l => l.Time.TimeId == timeId);
                RetaFinalMeta? Meta(string nome)
                {
                    var k = reta.Objetivos.ToList().FindIndex(o => o.Nome == nome);
                    return k < 0 ? null : minha.Metas[k];
                }
                var lider = tabelas[j.LigaId][0];
                tabela = new ColetivaTabelaInput(j.Divisao, linha.Posicao, linha.Pontos, linha.Jogos, minha.JogosRestantes,
                    lider.Nome, lider.Pontos, LigaZonas.Zona(regra, linha.Posicao, tabelas[j.LigaId].Count),
                    Meta("Título"), Meta("Acesso direto"), Meta("Fugir da queda direta"),
                    daLiga?.Metas.FirstOrDefault(m => m.LigaId == j.LigaId)?.MetaPosicao);
            }

            ColetivaCopaInput? copa = null;
            if (j.Tipo == TipoCompetition.Copa)
            {
                bool? avancou = j.Fase is null ? null : pro > contra ? true : pro < contra ? false
                    : j.PenaltisVencedorId is Guid vencedor ? vencedor == timeId : null;
                copa = new ColetivaCopaInput(j.Fase, avancou, j.Fase is null && j.Numero > 0 ? linha?.Posicao : null, linha?.Jogos ?? 0);
            }

            var proximo = proximos.TryGetValue(timeId, out var prox) ? prox : ((Guid PartidaId, Guid RivalId, Guid LigaId)?)null;
            return new ColetivaJogoInput(
                emCasa ? j.Casa : j.Fora, emCasa ? j.Fora : j.Casa, NomeDoTecnico(rivalId),
                LigaLabels.Competicao(j.Tipo, j.Divisao), Etapa(j.Tipo, j.Numero, j.Fase),
                pro, contra, emCasa, classicos.ContainsKey(j.PartidaId),
                gols.Select(e => new ColetivaGolInput(e.Minuto, e.TimeId == timeId, e.Name)).ToList(),
                jogadores, sequencia,
                NaRegua(j.Temporada, timeId) is double eu && NaRegua(j.Temporada, rivalId) is double ele ? eu - ele : null,
                tabela, copa, daLiga?.Confianca, daLiga?.Ultimato is not null,
                proximo is { } a ? nomes.GetValueOrDefault(a.RivalId) : null, NomeDoTecnico(proximo?.RivalId),
                proximo is { } b && classicos.ContainsKey(b.PartidaId),
                proximo is { } c && ligas.Any(l => l.LigaId == c.LigaId && l.Tipo == TipoCompetition.Liga)
                    && tabelas.GetValueOrDefault(c.LigaId)?[0] is { Jogos: > 2 } primeiro && primeiro.TimeId == c.RivalId);
        }

        return new Dados { ComGente = passagens.Select(p => p.TimeId).ToHashSet(), Tecnicos = tecnicos, Input = Input };
    }
}
