using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Fc25Draft.Infra.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Web.Extensions.Endpoints
{
    /// <summary>Endpoints usados pelo Editor PES (programa no PC do admin que edita o save do jogo).</summary>
    public static class PesEndpoints
    {
        public static IEndpointRouteBuilder MapPesEndpoints(this IEndpointRouteBuilder routes)
        {
            var pes = routes.MapGroup("/admin/pes").RequireAuthorization("AdminOnly");

            // Todos os jogadores com o ID do PES ligado, numa chamada só.
            pes.MapGet("/ligacoes", async (DraftDbContext db, CancellationToken ct) =>
            {
                // Sobe e desce das academias: onde cada cedido joga agora (o time da base ou o clube do sócio).
                var cedidos = await db.CessoesValendo().AsNoTracking()
                    .Select(c => new
                    {
                        c.PlayerId,
                        Base = c.Tipo == TipoCessaoAcademia.Descida,
                        Time = c.Tipo == TipoCessaoAcademia.Descida ? c.Academia.TimeBase.TeamName : c.Time.TeamName
                    })
                    .ToDictionaryAsync(c => c.PlayerId, ct);
                var lista = await db.Players
                    .AsNoTracking()
                    .OrderBy(p => p.PlayerId)
                    .Select(p => new LigacaoPesDto(
                        p.PlayerId,
                        p.Name,
                        p.PositionId,
                        p.Age,
                        p.Overall,
                        p.TeamRosters.Select(r => r.Team.TeamName).FirstOrDefault(),
                        p.Atributos == null ? null : p.Atributos.PesId,
                        p.TeamRosters.Select(r => r.NumeroCamisa).FirstOrDefault(),
                        null,
                        false))
                    .ToListAsync(ct);
                return Results.Ok(cedidos.Count == 0 ? lista : lista
                    .Select(l => cedidos.TryGetValue(l.PlayerId, out var c) ? l with { CedidoPara = c.Time, CedidoBase = c.Base } : l)
                    .ToList());
            });

            // Escalação ATIVA de cada time (só ela; as outras salvas ficam de fora), para o editor pôr no save:
            // a posição do catálogo em cada lugar (é ela que diz o papel no jogo), o ID do PES, onde o lugar
            // aparece no campo desenhado do site (o editor usa para saber quem fica à esquerda/direita), as
            // funções especiais, as instruções e as substituições automáticas.
            pes.MapGet("/escalacoes", async (DraftDbContext db, CancellationToken ct) =>
            {
                // Rodada em andamento: o time travado vai com o retrato de quando travou, não com a escalação de agora.
                var linhasAtivas = await db.TeamLineups
                    .AsNoTracking()
                    .AsSplitQuery()
                    .Where(l => l.IsActive)
                    .Include(l => l.Team)
                    .Include(l => l.Slots).ThenInclude(s => s.Player!).ThenInclude(p => p.Atributos)
                    .Include(l => l.OffensiveInstructions)
                    .Include(l => l.DefensiveInstructions)
                    .Include(l => l.AdvancedInstructions)
                    .ToListAsync(ct);
                var travadas = await EscalacoesTravadas.ValendoAsync(db, null, null, ct);
                if (travadas.Count > 0)
                {
                    linhasAtivas.RemoveAll(l => travadas.ContainsKey(l.TeamId));
                    var retratos = travadas.Where(t => t.Value is not null).ToList();
                    var idsJogadores = retratos.SelectMany(t => EscalacoesTravadas.Jogadores(t.Value!)).Distinct().ToList();
                    var jogadoresDoRetrato = await db.Players.AsNoTracking()
                        .Include(p => p.Atributos)
                        .Where(p => idsJogadores.Contains(p.PlayerId))
                        .ToDictionaryAsync(p => p.PlayerId, ct);
                    var idsTimes = retratos.Select(t => t.Key).ToList();
                    var timesDoRetrato = await db.Teams.AsNoTracking()
                        .Where(t => idsTimes.Contains(t.TeamId))
                        .ToDictionaryAsync(t => t.TeamId, ct);
                    foreach (var (timeId, retrato) in retratos)
                        if (timesDoRetrato.TryGetValue(timeId, out var time))
                            linhasAtivas.Add(EscalacoesTravadas.ParaEntidade(retrato!, time, jogadoresDoRetrato));
                }

                var ativas = linhasAtivas
                    .OrderBy(l => l.Team.TeamName)
                    .Select(l => new
                    {
                        Time = l.Team.TeamName,
                        l.Formation,
                        l.UpdatedAt,
                        l.AutoSubstitution,
                        Funcoes = new[]
                        {
                            l.CaptainPlayerId, l.ShortFreeKick1PlayerId, l.ShortFreeKick2PlayerId, l.LongFreeKickPlayerId,
                            l.PenaltiesPlayerId, l.CornerLeftPlayerId, l.CornerRightPlayerId,
                            l.AttackingPlayer1Id, l.AttackingPlayer2Id, l.AttackingPlayer3Id
                        },
                        Of = l.OffensiveInstructions,
                        De = l.DefensiveInstructions,
                        Av = l.AdvancedInstructions,
                        Lugares = l.Slots
                            .OrderBy(s => s.IsBench).ThenBy(s => s.Order)
                            .Select(s => new
                            {
                                s.SlotCode,
                                s.DisplayName,
                                s.IsBench,
                                s.PlayerId,
                                Jogador = s.Player == null ? null : s.Player.Name,
                                PositionId = s.Player == null ? (short)0 : s.Player.PositionId,
                                Overall = s.Player == null ? 0 : s.Player.Overall,
                                Idade = s.Player == null ? null : s.Player.Age,
                                Atributos = s.Player == null ? null : s.Player.Atributos,
                                PesId = s.Player == null || s.Player.Atributos == null ? null : s.Player.Atributos.PesId
                            })
                            .ToList()
                    })
                    .ToList();

                // ID do PES de quem aparece nas funções e instruções (pode não estar entre os titulares)
                var citados = ativas
                    .SelectMany(l => l.Funcoes.Concat(new[]
                    {
                        l.Av?.AttackPlayer1Id, l.Av?.AttackPlayer2Id, l.Av?.DefensePlayer1Id, l.Av?.DefensePlayer2Id
                    }))
                    .Where(id => id != null).Select(id => id!.Value).Distinct().ToList();
                var pesDe = await db.PlayerAtributos.AsNoTracking()
                    .Where(a => citados.Contains(a.PlayerId))
                    .Select(a => new { a.PlayerId, a.PesId })
                    .ToDictionaryAsync(a => a.PlayerId, a => a.PesId, ct);
                foreach (var s in ativas.SelectMany(l => l.Lugares).Where(s => s.PlayerId != null))
                    pesDe.TryAdd(s.PlayerId!.Value, s.PesId);
                JogadorPesRefDto? Ref(int? id) => id is { } v ? new JogadorPesRefDto(v, pesDe.GetValueOrDefault(v)) : null;

                // "Melhor na função": o site escolhe o titular (MelhorNaFuncao) e o editor grava esse no jogo.
                string[] ordemFuncoes =
                {
                    MelhorNaFuncao.Capitao, MelhorNaFuncao.FaltaCurta1, MelhorNaFuncao.FaltaCurta2, MelhorNaFuncao.FaltaLonga,
                    MelhorNaFuncao.Penaltis, MelhorNaFuncao.EscanteioEsquerdo, MelhorNaFuncao.EscanteioDireito,
                    MelhorNaFuncao.Ataque1, MelhorNaFuncao.Ataque2, MelhorNaFuncao.Ataque3
                };

                await CatalogoEscalacaoService.AtualizarSeMudouAsync(db, ct);
                var catalogo = LineupTemplateCatalog.Atual;
                var posicoes = catalogo.Posicoes.ToDictionary(p => p.Codigo, StringComparer.OrdinalIgnoreCase);
                var idDaSigla = LineupTemplateCatalog.SiglasPes.ToDictionary(x => x.Value, x => x.Key, StringComparer.OrdinalIgnoreCase);

                return Results.Ok(ativas.Select(l =>
                {
                    var formacao = catalogo.Formacoes.FirstOrDefault(f =>
                        string.Equals(f.Nome, l.Formation, StringComparison.OrdinalIgnoreCase));
                    var titulares = l.Lugares.Where(s => !s.IsBench).ToList();
                    // Lugar vazio entra com id negativo só para achar o ponto dele no campo.
                    var campo = CampoDaEscalacao
                        .Posicionar(titulares.Select((s, i) => (s.PlayerId ?? -1 - i, (string?)s.SlotCode, (int)s.PositionId)), mandante: true)
                        .GroupBy(p => p.JogadorId)
                        .ToDictionary(g => g.Key, g => g.First());
                    FuncoesPesDto Funcoes(int?[] doSite, List<MelhorNaFuncao.Candidato> candidatos)
                    {
                        var (f, escolhidas) = MelhorNaFuncao.Completar(
                            ordemFuncoes.Select((nome, k) => (nome, doSite[k])).ToDictionary(x => x.nome, x => x.Item2),
                            candidatos);
                        JogadorPesRefDto? R(string nome) => Ref(f[nome]) is { } r
                            ? r with { MelhorNaFuncao = escolhidas.Contains(nome) }
                            : null;
                        return new FuncoesPesDto(R(ordemFuncoes[0]), R(ordemFuncoes[1]), R(ordemFuncoes[2]), R(ordemFuncoes[3]),
                            R(ordemFuncoes[4]), R(ordemFuncoes[5]), R(ordemFuncoes[6]), R(ordemFuncoes[7]), R(ordemFuncoes[8]),
                            R(ordemFuncoes[9]));
                    }

                    return new EscalacaoPesDto(
                        l.Time,
                        l.Formation,
                        l.UpdatedAt,
                        titulares.Select((s, i) =>
                        {
                            var sigla = formacao?.Lugares.FirstOrDefault(x =>
                                string.Equals(x.Codigo, s.SlotCode, StringComparison.OrdinalIgnoreCase))?.Posicao;
                            var podem = sigla != null && posicoes.TryGetValue(sigla, out var p) ? p.PodemJogar : Array.Empty<short>();
                            var ponto = campo[s.PlayerId ?? -1 - i];
                            return new LugarPesDto(s.SlotCode, s.DisplayName, sigla,
                                sigla != null && idDaSigla.TryGetValue(sigla, out var id) ? id : null,
                                podem, Math.Round(ponto.X, 1), Math.Round(ponto.Y, 1), s.PlayerId, s.Jogador, s.PesId);
                        }).ToList(),
                        l.Lugares.Where(s => s.IsBench && s.PlayerId != null)
                            .Select(s => new ReservaPesDto(s.PlayerId!.Value, s.Jogador ?? "", s.PesId))
                            .ToList(),
                        l.AutoSubstitution,
                        Funcoes(l.Funcoes, titulares
                            .Where(s => s.PlayerId != null)
                            .Select(s => new MelhorNaFuncao.Candidato(s.PlayerId!.Value, s.PositionId, s.Overall, s.Idade, s.Atributos))
                            .ToList()),
                        new InstrucoesPesDto(
                            l.Of?.OffensiveStyle, l.Of?.Playmaker, l.Of?.AttackArea, l.Of?.Positioning, l.Of?.SupportRange,
                            l.De?.DefensiveStyle, l.De?.ContainmentArea, l.De?.Pressure, l.De?.DefensiveLine, l.De?.Density,
                            l.Av?.Attack1, Ref(l.Av?.AttackPlayer1Id), l.Av?.Attack2, Ref(l.Av?.AttackPlayer2Id),
                            l.Av?.Defense1, Ref(l.Av?.DefensePlayer1Id), l.Av?.Defense2, Ref(l.Av?.DefensePlayer2Id)));
                }).ToList());
            });

            // O editor gravou estas escalações no jogo: dá baixa no aviso "Mudanças desde a última vez que você viu"
            // de /admin/escalacoes, como o botão "Marcar como visto". Só a versão que o editor leu (atualizadaEmUtc
            // do GET acima): se o time salvou de novo depois, a mudança nova continua avisando.
            pes.MapPost("/escalacoes/vistas", async (DraftDbContext db, ITeamLineupService lineups,
                List<EscalacaoVistaRequest> itens, CancellationToken ct) =>
            {
                var marcadas = new List<string>();
                var mudaramDepois = new List<string>();
                var naoAchadas = new List<string>();
                foreach (var item in itens ?? [])
                {
                    var ativas = await db.TeamLineups.AsNoTracking()
                        .Where(l => l.IsActive && l.Team.TeamName == item.TeamName)
                        .Select(l => l.LineupId)
                        .ToListAsync(ct);
                    if (ativas.Count != 1)
                    {
                        naoAchadas.Add(item.TeamName);
                        continue;
                    }
                    if (await lineups.AcknowledgeLineupAsync(ativas[0], item.AtualizadaEmUtc, ct))
                        marcadas.Add(item.TeamName);
                    else
                        mudaramDepois.Add(item.TeamName);
                }
                return Results.Ok(new { marcadas, mudaramDepois, naoAchadas });
            });

            // Liga de base: o sorteio do Editor PES (times da Série B do jogo, formação e elenco de cada um).
            pes.MapPut("/liga-base", async (ILigaBaseService ligaBase, LigaBaseRequest request, CancellationToken ct) =>
            {
                try
                {
                    return Results.Ok(await ligaBase.DefinirAsync(request, ct));
                }
                catch (InvalidOperationException ex)
                {
                    return Results.BadRequest(new { message = ex.Message });
                }
            });

            // Elencos das academias para o Editor PES montar os times da Liga de Base no jogo: o time da base (nome no
            // jogo = nome do time no site) e os jogadores com vínculo aberto (atletas + complementos), com o ID do PES.
            pes.MapGet("/academias-elencos", async (DraftDbContext db, CancellationToken ct) =>
            {
                var academias = await db.Academias.AsNoTracking()
                    .OrderBy(a => a.Nome)
                    .Select(a => new { a.AcademiaId, a.Nome, a.TimeBaseId, Time = a.TimeBase.TeamName })
                    .ToListAsync(ct);
                // Sobe e desce: quem subiu sai do time da base; quem desceu do clube de um sócio entra nele.
                var subidos = (await db.CessoesValendo().Where(c => c.Tipo == TipoCessaoAcademia.Subida)
                    .Select(c => c.PlayerId).ToListAsync(ct)).ToHashSet();
                var vinculos = (await db.AcademiaVinculos.AsNoTracking()
                    .Where(v => v.SaidaEm == null)
                    .Select(v => new
                    {
                        v.AcademiaId,
                        v.Complemento,
                        v.PlayerId,
                        v.Jogador.Name,
                        v.Jogador.PositionId,
                        v.Jogador.Age,
                        v.Jogador.Overall,
                        PesId = v.Jogador.Atributos == null ? null : v.Jogador.Atributos.PesId
                    })
                    .ToListAsync(ct))
                    .Where(v => !subidos.Contains(v.PlayerId))
                    .Concat(await db.CessoesValendo().AsNoTracking()
                        .Where(c => c.Tipo == TipoCessaoAcademia.Descida)
                        .Select(c => new
                        {
                            c.AcademiaId,
                            Complemento = false,
                            c.PlayerId,
                            c.Jogador.Name,
                            c.Jogador.PositionId,
                            c.Jogador.Age,
                            c.Jogador.Overall,
                            PesId = c.Jogador.Atributos == null ? null : c.Jogador.Atributos.PesId
                        })
                        .ToListAsync(ct))
                    .ToList();
                var comEscalacao = (await db.TeamLineups.AsNoTracking().Where(l => l.IsActive).Select(l => l.TeamId).ToListAsync(ct)).ToHashSet();
                return Results.Ok(academias.Select(a => new
                {
                    academia = a.Nome,
                    teamName = a.Time,
                    temEscalacao = comEscalacao.Contains(a.TimeBaseId),
                    jogadores = vinculos.Where(v => v.AcademiaId == a.AcademiaId)
                        .OrderBy(v => v.Complemento).ThenByDescending(v => v.Overall)
                        .Select(v => new
                        {
                            playerId = v.PlayerId,
                            pesId = v.PesId,
                            nome = v.Name,
                            positionId = v.PositionId,
                            idade = v.Age,
                            overall = v.Overall,
                            complemento = v.Complemento
                        })
                }));
            });

            // Camisas que estão no jogo: preenche só quem ainda não tem número no site (nunca troca o do técnico).
            pes.MapPut("/camisas", async (ICamisasService camisas, List<CamisaRequest> itens, CancellationToken ct) =>
                Results.Ok(await camisas.PreencherDoPesAsync(itens, ct)));

            // Grava as ligações conferidas no editor; os atributos vêm da base do PES embutida.
            // ?atualizarAtributos=true: quem já estava ligado também recebe os atributos da base.
            pes.MapPut("/ligacoes", async (IBasePesService basePes, List<DefinirLigacaoPesDto> itens,
                bool? atualizarAtributos, CancellationToken ct) =>
            {
                try
                {
                    return Results.Ok(await basePes.DefinirLigacoesAsync(itens, atualizarAtributos ?? false, ct));
                }
                catch (ArgumentException ex)
                {
                    return Results.BadRequest(new { message = ex.Message });
                }
            });

            // Quantos anos somar à idade do jogo (2008) para um jogador novo entrar com a idade da liga.
            pes.MapGet("/idade-da-liga", async (IIdadesService idades, CancellationToken ct) =>
                Results.Ok(await idades.GetIdadeDaLigaAsync(ct)));

            // Aposentados: o editor tira dos clubes no save.
            pes.MapGet("/aposentados", async (IAposentadoriaService aposentadoria, CancellationToken ct) =>
                Results.Ok(await aposentadoria.ListAposentadosParaPesAsync(ct)));

            // Evoluções feitas no site (venda rápida) que o editor ainda tem que gravar no save.
            pes.MapGet("/evolucoes", async (ISincronizacaoPesService sync, CancellationToken ct) =>
                Results.Ok(await sync.EvolucoesPendentesAsync(ct)));

            // Depois de gravar o save: confirma as evoluções aplicadas e manda os atributos que ficaram no jogo.
            pes.MapPost("/sincronizar", async (ISincronizacaoPesService sync, SincronizarPesDto dados, CancellationToken ct) =>
            {
                try
                {
                    return Results.Ok(await sync.SincronizarAsync(dados, ct));
                }
                catch (ArgumentException ex)
                {
                    return Results.BadRequest(new { message = ex.Message });
                }
            });

            // Overall de todos pela fórmula do PES. ?gravar=true grava; sem ele, só mostra o que mudaria.
            pes.MapPost("/recalcular-overall", async (ISincronizacaoPesService sync, bool? gravar, CancellationToken ct) =>
                Results.Ok(await sync.RecalcularTodosAsync(gravar ?? false, ct)));

            return routes;
        }
    }
}
