using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Entrevista coletiva (página /coletiva, admin em /admin/coletiva). As regras de quando cada pergunta aparece
/// estão em <see cref="Coletivas"/>; aqui ficam os dados do jogo, as respostas e a votação.
/// </summary>
public partial class ColetivaService : IColetivaService
{
    private readonly DraftDbContext _db;
    private readonly IDiretoriaService _diretoria;
    private readonly IClassicoService _classicos;
    private readonly IPerfilTreinadorService _perfis;
    private readonly TimeProvider _time;

    public ColetivaService(DraftDbContext db, IDiretoriaService diretoria, IClassicoService classicos,
        IPerfilTreinadorService perfis, TimeProvider? time = null)
    {
        _db = db;
        _diretoria = diretoria;
        _classicos = classicos;
        _perfis = perfis;
        _time = time ?? TimeProvider.System;
    }

    private DateTime Agora => _time.GetUtcNow().UtcDateTime;

    /// <summary>Os ajustes; no primeiro uso, cria com o banco de perguntas de fábrica.</summary>
    private async Task<ColetivaConfig> ConfigAsync(CancellationToken ct)
    {
        if (await _db.ColetivaConfigs.AsNoTracking().FirstOrDefaultAsync(ct) is { } pronta) return pronta;

        var agora = Agora;
        var nova = new ColetivaConfig { Desde = agora };
        _db.ColetivaConfigs.Add(nova);
        _db.ColetivaPerguntas.AddRange(ColetivaPerguntasDeFabrica.Lista.Select(m => new ColetivaPergunta
        {
            PerguntaId = Guid.NewGuid(), Situacao = m.Situacao, Texto = m.Texto, Respostas = m.Respostas, CriadaEm = agora
        }));
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Outra tela criou no mesmo instante: vale a dela.
            _db.ChangeTracker.Clear();
            return await _db.ColetivaConfigs.AsNoTracking().FirstAsync(ct);
        }
        _db.ChangeTracker.Clear();
        return nova;
    }

    // ── Página ───────────────────────────────────────────────────────────────

    private const int RecentesNaPagina = 12;
    private const int EleitasNaPagina = 6;

    public async Task<ColetivaPaginaDto> PaginaAsync(string? token, CancellationToken ct)
    {
        var cfg = await ConfigAsync(ct);
        var eu = await _db.AcessoPorTokenAsync(token, ct);
        var agora = Agora;

        var pendentes = eu is null
            ? Array.Empty<ColetivaDto>()
            : await MontarAsync(_db.Coletivas.Where(c => c.TimeId == eu.TimeId && c.RespondidaEm == null && c.FechaEm > agora)
                .OrderBy(c => c.FechaEm), false, ct);
        var recentes = await MontarAsync(_db.Coletivas.Where(c => c.RespondidaEm != null)
            .OrderByDescending(c => c.RespondidaEm).Take(RecentesNaPagina), false, ct);

        return new ColetivaPaginaDto(cfg.Ativa, cfg.Moral, cfg.HorasParaResponder, eu?.TimeId, pendentes,
            await VotacoesAsync(eu?.TreinadorId, ct), await EleitasAsync(EleitasNaPagina, ct), recentes, await PresencaAsync(ct));
    }

    public async Task<IReadOnlyList<ColetivaDto>> PendentesAsync(string? token, CancellationToken ct)
    {
        if (await _db.AcessoPorTokenAsync(token, ct) is not { } eu) return Array.Empty<ColetivaDto>();
        var agora = Agora;
        return await MontarAsync(_db.Coletivas
            .Where(c => c.TimeId == eu.TimeId && c.RespondidaEm == null && c.FechaEm > agora).OrderBy(c => c.FechaEm), false, ct);
    }

    public async Task<IReadOnlyList<ColetivaDto>> DaPartidaAsync(Guid partidaId, CancellationToken ct) =>
        await MontarAsync(_db.Coletivas.Where(c => c.PartidaId == partidaId && c.RespondidaEm != null).OrderBy(c => c.RespondidaEm), false, ct);

    private async Task<ColetivaDto[]> MontarAsync(IQueryable<Coletiva> consulta, bool comOcultas, CancellationToken ct)
    {
        var linhas = await consulta.AsNoTracking()
            .Select(c => new
            {
                C = c,
                Time = c.Time.TeamName,
                Casa = c.Partida.TimeCasa.TeamName, Fora = c.Partida.TimeFora.TeamName, c.Partida.GolsCasa, c.Partida.GolsFora,
                c.Partida.RodadaId, c.Partida.Rodada.Numero, c.Partida.Rodada.Liga.Tipo, c.Partida.Rodada.Liga.Divisao,
                Fase = _db.LigaKnockoutJogos.Where(k => k.PartidaId == c.PartidaId).Select(k => (FaseKnockout?)k.Fase).FirstOrDefault(),
                Itens = c.Itens.OrderBy(i => i.Ordem).ToList()
            })
            .ToListAsync(ct);
        if (linhas.Count == 0) return Array.Empty<ColetivaDto>();

        var pessoas = await PessoasAsync(linhas.Select(l => l.C.TreinadorId ?? l.C.TecnicoId), ct);
        return linhas.Select(l => new ColetivaDto(
                l.C.ColetivaId, l.C.PartidaId, l.RodadaId, l.C.TimeId, l.Time,
                $"{l.Casa} {l.GolsCasa} x {l.GolsFora} {l.Fora}", LigaLabels.Competicao(l.Tipo, l.Divisao), Etapa(l.Tipo, l.Numero, l.Fase),
                (l.C.TreinadorId ?? l.C.TecnicoId) is Guid quem ? pessoas.GetValueOrDefault(quem) : null,
                l.C.CriadaEm, l.C.FechaEm, l.C.RespondidaEm, l.C.Moral,
                l.Itens.Where(i => comOcultas || !i.Oculta)
                    .Select(i => new ColetivaItemDto(i.ItemId, i.Situacao, i.Pergunta, i.Opcoes, i.Resposta, i.Propria, i.Oculta)).ToArray()))
            .Where(c => c.Itens.Count > 0)
            .ToArray();
    }

    private async Task<Dictionary<Guid, PerfilTreinadorDto>> PessoasAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var lista = ids.OfType<Guid>().Distinct().ToList();
        if (lista.Count == 0) return new();
        var perfis = await _perfis.VariosAsync(lista, ct);
        var nomes = await _db.Treinadores.AsNoTracking().Where(t => lista.Contains(t.TreinadorId))
            .ToDictionaryAsync(t => t.TreinadorId, t => t.Nome, ct);
        return nomes.ToDictionary(n => n.Key, n => perfis.GetValueOrDefault(n.Key) ?? PerfilTreinadorDto.SoNome(n.Key, n.Value));
    }

    private static string Etapa(TipoCompetition tipo, int numero, FaseKnockout? fase) => fase switch
    {
        FaseKnockout.Final => "final",
        FaseKnockout.Semi1 or FaseKnockout.Semi2 => "semifinal",
        FaseKnockout.QF1 or FaseKnockout.QF2 or FaseKnockout.QF3 or FaseKnockout.QF4 => "quartas de final",
        FaseKnockout.PO1 or FaseKnockout.PO2 or FaseKnockout.PO3 or FaseKnockout.PO4 => "playoff",
        FaseKnockout.PlayIn_A or FaseKnockout.PlayIn_B or FaseKnockout.PlayIn_C => "play-in",
        _ when tipo == TipoCompetition.Supercopa => "Supercopa",
        _ => numero > 0 ? $"{numero}ª rodada" : "jogo decisivo"
    };

    // ── Resposta ─────────────────────────────────────────────────────────────

    public async Task<int> ResponderAsync(string? token, Guid coletivaId, IReadOnlyDictionary<Guid, string> respostas, CancellationToken ct)
    {
        var eu = await _db.AcessoPorTokenAsync(token, ct)
            ?? throw new InvalidOperationException("Entre com o seu token para responder.");
        var coletiva = await _db.Coletivas.AsNoTracking().Include(c => c.Itens).FirstOrDefaultAsync(c => c.ColetivaId == coletivaId, ct)
            ?? throw new InvalidOperationException("Essa coletiva não existe mais. Atualize a página.");
        if (coletiva.TimeId != eu.TimeId) throw new InvalidOperationException("Essa coletiva é de outro clube.");
        if (coletiva.RespondidaEm is not null) throw new InvalidOperationException("Essa coletiva já foi respondida.");
        var agora = Agora;
        if (agora >= coletiva.FechaEm) throw new InvalidOperationException("O prazo dessa coletiva acabou.");

        var prontas = new Dictionary<Guid, (string Texto, bool Propria)>();
        foreach (var item in coletiva.Itens)
        {
            // Uma linha só: a frase vira manchete.
            var texto = string.Join(' ', (respostas.GetValueOrDefault(item.ItemId) ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (texto.Length == 0) throw new InvalidOperationException("Responda todas as perguntas.");
            var pronta = item.Opcoes.Contains(texto);
            if (!pronta && texto.Length > Coletivas.TamanhoDaResposta)
                throw new InvalidOperationException($"Cada resposta tem no máximo {Coletivas.TamanhoDaResposta} letras.");
            prontas[item.ItemId] = (texto, !pronta);
        }

        var moral = (await ConfigAsync(ct)).Moral;
        var estrategia = _db.Database.CreateExecutionStrategy();
        await estrategia.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            // Só pega quem ainda está aberta: técnico e auxiliar respondendo juntos não contam duas vezes.
            var pegou = await _db.Coletivas.Where(c => c.ColetivaId == coletivaId && c.RespondidaEm == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.RespondidaEm, agora)
                    .SetProperty(c => c.TreinadorId, eu.TreinadorId).SetProperty(c => c.Moral, moral), ct);
            if (pegou == 0) throw new InvalidOperationException("Essa coletiva já foi respondida.");

            foreach (var item in await _db.ColetivaItens.Where(i => i.ColetivaId == coletivaId).ToListAsync(ct))
                (item.Resposta, item.Propria) = prontas[item.ItemId];
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });
        _db.ChangeTracker.Clear();
        return moral;
    }

    // ── Votação ──────────────────────────────────────────────────────────────

    private sealed record RodadaAberta(Guid RodadaId, string Titulo, DateTime? FechaEm, bool Venceu);

    /// <summary>Rodadas com alguém respondendo e ainda sem frase eleita.</summary>
    private async Task<List<RodadaAberta>> RodadasAbertasAsync(CancellationToken ct)
    {
        var coletivas = await _db.Coletivas.AsNoTracking()
            .Where(c => !_db.ColetivaFrases.Any(f => f.RodadaId == c.Partida.RodadaId))
            .Select(c => new
            {
                c.PartidaId, c.Partida.RodadaId, c.CriadaEm, c.FechaEm, c.RespondidaEm, c.Partida.Rodada.Numero,
                c.Partida.Rodada.Liga.Tipo, c.Partida.Rodada.Liga.Divisao,
                Fase = _db.LigaKnockoutJogos.Where(k => k.PartidaId == c.PartidaId).Select(k => (FaseKnockout?)k.Fase).FirstOrDefault()
            })
            .ToListAsync(ct);
        var ids = coletivas.Select(c => c.RodadaId).Distinct().ToList();
        if (ids.Count == 0) return new();

        var comJogoPorVir = (await _db.LigaPartidas.AsNoTracking()
                .Where(p => ids.Contains(p.RodadaId) && p.Status != PartidaStatus.Encerrada)
                .Select(p => p.RodadaId).Distinct().ToListAsync(ct))
            .ToHashSet();

        var agora = Agora;
        return coletivas.GroupBy(c => c.RodadaId)
            .Where(g => g.Any(c => c.RespondidaEm != null) || g.All(c => c.FechaEm <= agora))
            .Select(g =>
            {
                var c = g.First();
                var fecha = Coletivas.FimDaVotacao(g.Select(x => (x.RespondidaEm, x.FechaEm)));
                var esperando = comJogoPorVir.Contains(g.Key) && agora < g.Max(x => x.CriadaEm).AddDays(Coletivas.DiasEsperandoARodada);
                return new RodadaAberta(g.Key, Titulo(c.Tipo, c.Divisao, c.Numero, c.Fase), esperando ? null : fecha, !esperando && agora >= fecha);
            })
            .ToList();
    }

    private static string Titulo(TipoCompetition tipo, Divisao? divisao, int numero, FaseKnockout? fase)
    {
        var competicao = LigaLabels.Competicao(tipo, divisao);
        var etapa = Etapa(tipo, numero, fase);
        return competicao == etapa ? competicao : $"{competicao} · {etapa}";
    }

    private async Task<IReadOnlyList<ColetivaVotacaoDto>> VotacoesAsync(Guid? eu, CancellationToken ct)
    {
        var abertas = (await RodadasAbertasAsync(ct)).Where(r => !r.Venceu).ToList();
        if (abertas.Count == 0) return Array.Empty<ColetivaVotacaoDto>();

        var ids = abertas.Select(r => r.RodadaId).ToList();
        var frases = await FrasesAsync(_db.ColetivaItens.Where(i => ids.Contains(i.Coletiva.Partida.RodadaId)), ct);
        var votos = await _db.ColetivaVotos.AsNoTracking().Where(v => ids.Contains(v.RodadaId))
            .Select(v => new { v.RodadaId, v.TreinadorId, v.ItemId }).ToListAsync(ct);

        return abertas
            .Select(r => new ColetivaVotacaoDto(r.RodadaId, r.Titulo, r.FechaEm, votos.Count(v => v.RodadaId == r.RodadaId),
                votos.FirstOrDefault(v => v.RodadaId == r.RodadaId && v.TreinadorId == eu)?.ItemId,
                frases.Where(f => f.RodadaId == r.RodadaId).Select(f => f.Dto).ToArray()))
            .Where(v => v.Frases.Count > 0)
            .OrderBy(v => v.FechaEm ?? DateTime.MaxValue)
            .ToArray();
    }

    private sealed record FraseNaRodada(Guid RodadaId, DateTime RespondidaEm, Guid TreinadorId, ColetivaFraseDto Dto);

    /// <summary>Frases no ar (respondidas e não ocultas), de quem falou primeiro para quem falou por último.</summary>
    private async Task<List<FraseNaRodada>> FrasesAsync(IQueryable<ColetivaItem> itens, CancellationToken ct)
    {
        var linhas = await itens.AsNoTracking()
            .Where(i => !i.Oculta && i.Resposta != null && i.Coletiva.RespondidaEm != null && i.Coletiva.TreinadorId != null)
            .OrderBy(i => i.Coletiva.RespondidaEm).ThenBy(i => i.Ordem)
            .Select(i => new
            {
                i.ItemId, i.Pergunta, Resposta = i.Resposta!, i.Coletiva.TimeId, Time = i.Coletiva.Time.TeamName,
                TreinadorId = i.Coletiva.TreinadorId!.Value, i.Coletiva.Partida.RodadaId, Em = i.Coletiva.RespondidaEm!.Value
            })
            .ToListAsync(ct);
        var pessoas = await PessoasAsync(linhas.Select(l => (Guid?)l.TreinadorId), ct);
        return linhas
            .Where(l => pessoas.ContainsKey(l.TreinadorId))
            .Select(l => new FraseNaRodada(l.RodadaId, l.Em, l.TreinadorId,
                new ColetivaFraseDto(l.ItemId, l.TimeId, l.Time, pessoas[l.TreinadorId], l.Pergunta, l.Resposta, null)))
            .ToList();
    }

    public async Task VotarAsync(string? token, Guid itemId, CancellationToken ct)
    {
        var eu = await _db.AcessoPorTokenAsync(token, ct)
            ?? throw new InvalidOperationException("Só treinador ou auxiliar com clube vota. Entre com o seu token.");
        var item = await _db.ColetivaItens.AsNoTracking()
            .Where(i => i.ItemId == itemId && !i.Oculta && i.Resposta != null)
            .Select(i => new { i.Coletiva.TimeId, i.Coletiva.TreinadorId, i.Coletiva.Partida.RodadaId })
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("Essa frase saiu do ar.");
        if (item.TimeId == eu.TimeId || item.TreinadorId == eu.TreinadorId)
            throw new InvalidOperationException("Não vale votar na frase do próprio clube.");
        if ((await RodadasAbertasAsync(ct)).FirstOrDefault(r => r.RodadaId == item.RodadaId) is not { Venceu: false })
            throw new InvalidOperationException("A votação dessa rodada já fechou.");

        _db.ChangeTracker.Clear();
        var voto = await _db.ColetivaVotos.FirstOrDefaultAsync(v => v.RodadaId == item.RodadaId && v.TreinadorId == eu.TreinadorId, ct);
        if (voto is null)
        {
            voto = new ColetivaVoto { RodadaId = item.RodadaId, TreinadorId = eu.TreinadorId };
            _db.ColetivaVotos.Add(voto);
        }
        (voto.ItemId, voto.Em) = (itemId, Agora);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Dois cliques juntos: o primeiro voto já entrou; o segundo só troca a frase.
            _db.ChangeTracker.Clear();
            await _db.ColetivaVotos.Where(v => v.RodadaId == item.RodadaId && v.TreinadorId == eu.TreinadorId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.ItemId, itemId), ct);
        }
        _db.ChangeTracker.Clear();
    }

    /// <summary>Fecha as votações vencidas: a frase eleita dá 1 pacote do álbum a quem falou.</summary>
    private async Task ApurarAsync(CancellationToken ct)
    {
        foreach (var rodada in (await RodadasAbertasAsync(ct)).Where(r => r.Venceu))
        {
            var frases = await FrasesAsync(_db.ColetivaItens.Where(i => i.Coletiva.Partida.RodadaId == rodada.RodadaId), ct);
            var votos = (await _db.ColetivaVotos.AsNoTracking().Where(v => v.RodadaId == rodada.RodadaId)
                    .GroupBy(v => v.ItemId).Select(g => new { g.Key, Total = g.Count() }).ToListAsync(ct))
                .ToDictionary(v => v.Key, v => v.Total);
            var vencedora = Coletivas.Vencedora(frases.Select(f => (f.Dto.ItemId, votos.GetValueOrDefault(f.Dto.ItemId), f.RespondidaEm)));

            _db.ChangeTracker.Clear();
            var agora = Agora;
            _db.ColetivaFrases.Add(new ColetivaFrase
            {
                RodadaId = rodada.RodadaId, ItemId = vencedora?.ItemId, Votos = vencedora?.Votos ?? 0, ApuradaEm = agora
            });
            if (vencedora is { } v)
            {
                var album = await _db.Albuns.AsNoTracking().Where(a => a.Ativo).Select(a => (Guid?)a.AlbumId).FirstOrDefaultAsync(ct);
                _db.PacotesGanhos.Add(new PacoteGanho
                {
                    PacoteId = Guid.NewGuid(),
                    TreinadorId = frases.First(f => f.Dto.ItemId == v.ItemId).TreinadorId,
                    AlbumId = album,
                    Origem = PacoteGanho.OrigemColetiva,
                    Chave = $"{PacoteGanho.OrigemColetiva}:{rodada.RodadaId:N}",
                    Motivo = $"Frase da rodada · {rodada.Titulo}",
                    CriadoEm = agora
                });
            }

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException) when (_db.ColetivaFrases.AsNoTracking().Any(f => f.RodadaId == rodada.RodadaId))
            {
                // Outra checagem apurou primeiro: a frase e o pacote já estão lá.
            }
            _db.ChangeTracker.Clear();
        }
    }

    private async Task<IReadOnlyList<ColetivaEleitaDto>> EleitasAsync(int? limite, CancellationToken ct)
    {
        var consulta = _db.ColetivaFrases.AsNoTracking().Where(f => f.ItemId != null && !f.Item!.Oculta)
            .OrderByDescending(f => f.ApuradaEm)
            .Select(f => new
            {
                f.RodadaId, ItemId = f.ItemId!.Value, f.Votos, f.ApuradaEm, f.Rodada.Numero, f.Rodada.Liga.Tipo, f.Rodada.Liga.Divisao,
                Fase = _db.LigaKnockoutJogos.Where(k => k.PartidaId == f.Item!.Coletiva.PartidaId).Select(k => (FaseKnockout?)k.Fase).FirstOrDefault()
            });
        var eleitas = await (limite is int n ? consulta.Take(n) : consulta).ToListAsync(ct);
        if (eleitas.Count == 0) return Array.Empty<ColetivaEleitaDto>();

        var ids = eleitas.Select(e => e.ItemId).ToList();
        var frases = (await FrasesAsync(_db.ColetivaItens.Where(i => ids.Contains(i.ItemId)), ct)).ToDictionary(f => f.Dto.ItemId, f => f.Dto);
        return eleitas.Where(e => frases.ContainsKey(e.ItemId))
            .Select(e => new ColetivaEleitaDto(e.RodadaId, Titulo(e.Tipo, e.Divisao, e.Numero, e.Fase), e.ApuradaEm,
                frases[e.ItemId] with { Votos = e.Votos }))
            .ToArray();
    }

    /// <summary>Quem atende a imprensa na temporada atual. A chamada conta para quem comandava o clube, mesmo se o auxiliar respondeu.</summary>
    private async Task<IReadOnlyList<ColetivaPresencaDto>> PresencaAsync(CancellationToken ct)
    {
        if (await _diretoria.GetTemporadaAtualAsync(ct) is not int temporada) return Array.Empty<ColetivaPresencaDto>();
        var agora = Agora;
        var linhas = await _db.Coletivas.AsNoTracking()
            .Where(c => c.Partida.Rodada.Liga.Temporada == temporada && c.TecnicoId != null && (c.RespondidaEm != null || c.FechaEm <= agora))
            .Select(c => new { TecnicoId = c.TecnicoId!.Value, c.ColetivaId, Respondeu = c.RespondidaEm != null })
            .ToListAsync(ct);
        if (linhas.Count == 0) return Array.Empty<ColetivaPresencaDto>();

        var eleitas = await _db.ColetivaFrases.AsNoTracking()
            .Where(f => f.ItemId != null && f.Rodada.Liga.Temporada == temporada)
            .Select(f => f.Item!.ColetivaId).ToListAsync(ct);
        var pessoas = await PessoasAsync(linhas.Select(l => (Guid?)l.TecnicoId), ct);
        var ids = pessoas.Keys.ToList();
        var clubes = (await _db.TreinadorPassagens.AsNoTracking()
                .Where(p => p.Ate == null && ids.Contains(p.TreinadorId))
                .Select(p => new { p.TreinadorId, p.Time.TeamName }).ToListAsync(ct))
            .GroupBy(p => p.TreinadorId).ToDictionary(g => g.Key, g => g.First().TeamName);

        return linhas.Where(l => pessoas.ContainsKey(l.TecnicoId)).GroupBy(l => l.TecnicoId)
            .Select(g => new ColetivaPresencaDto(pessoas[g.Key], clubes.GetValueOrDefault(g.Key), g.Count(l => l.Respondeu), g.Count(),
                eleitas.Count(e => g.Any(l => l.ColetivaId == e))))
            .OrderByDescending(p => p.Percentual).ThenByDescending(p => p.Respondidas).ThenBy(p => p.Quem.NomeCurto, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    // ── Plantão ──────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<PlantaoNoticiaDto>> GetNoticiasAsync(CancellationToken ct)
    {
        var noticias = new List<PlantaoNoticiaDto>();

        foreach (var c in await MontarAsync(_db.Coletivas.Where(c => c.RespondidaEm != null), false, ct))
        {
            if (c.Quem is null || Coletivas.Manchete(c.Itens, i => i.Propria, i => i.Situacao) is not { Resposta: { } frase } item) continue;
            noticias.Add(new PlantaoNoticiaDto(c.RespondidaEm!.Value, PlantaoCategoria.Coletiva, "🎙️",
                $"{c.Quem.NomeCurto}: “{frase}”", $"{item.Pergunta} · {c.Placar}", "/coletiva", c.TimeNome));
        }

        foreach (var e in await EleitasAsync(null, ct))
            noticias.Add(new PlantaoNoticiaDto(e.ApuradaEm, PlantaoCategoria.Coletiva, "🏆",
                $"Frase da rodada é de {e.Frase.Quem.NomeCurto}: “{e.Frase.Resposta}”",
                $"{e.Titulo} · {e.Frase.Votos} {(e.Frase.Votos == 1 ? "voto" : "votos")}", "/coletiva", e.Frase.TimeNome));

        noticias.AddRange(await SilenciosAsync(ct));
        return noticias;
    }

    /// <summary>Quem não falou: uma notícia por rodada, quando o prazo de todos acabou.</summary>
    private async Task<List<PlantaoNoticiaDto>> SilenciosAsync(CancellationToken ct)
    {
        var agora = Agora;
        var mudos = await _db.Coletivas.AsNoTracking()
            .Where(c => c.RespondidaEm == null && c.TecnicoId != null)
            .Select(c => new
            {
                c.PartidaId, c.Partida.RodadaId, TecnicoId = c.TecnicoId!.Value, c.FechaEm, Time = c.Time.TeamName, c.Partida.Rodada.Numero,
                c.Partida.Rodada.Liga.Tipo, c.Partida.Rodada.Liga.Divisao,
                Fase = _db.LigaKnockoutJogos.Where(k => k.PartidaId == c.PartidaId).Select(k => (FaseKnockout?)k.Fase).FirstOrDefault()
            })
            .ToListAsync(ct);
        var pessoas = await PessoasAsync(mudos.Select(m => (Guid?)m.TecnicoId), ct);

        return mudos.GroupBy(m => m.RodadaId)
            .Where(g => g.All(m => m.FechaEm <= agora))
            .Select(g =>
            {
                var nomes = g.Where(m => pessoas.ContainsKey(m.TecnicoId)).Select(m => pessoas[m.TecnicoId].NomeCurto).Order().ToList();
                var quem = nomes.Count switch
                {
                    0 => null,
                    1 => $"{nomes[0]} não quis",
                    <= 4 => $"{string.Join(", ", nomes.Take(nomes.Count - 1))} e {nomes[^1]} não quiseram",
                    _ => $"{string.Join(", ", nomes.Take(3))} e mais {nomes.Count - 3} não quiseram"
                };
                var m = g.First();
                return quem is null ? null : new PlantaoNoticiaDto(g.Max(x => x.FechaEm), PlantaoCategoria.Coletiva, "🤐",
                    $"{quem} falar com a imprensa", Titulo(m.Tipo, m.Divisao, m.Numero, m.Fase), "/coletiva", m.Time);
            })
            .OfType<PlantaoNoticiaDto>()
            .ToList();
    }

    // ── Admin ────────────────────────────────────────────────────────────────

    private const int RespondidasNoAdmin = 40;

    public async Task<ColetivaAdminDto> AdminAsync(CancellationToken ct)
    {
        var cfg = await ConfigAsync(ct);
        var perguntas = await _db.ColetivaPerguntas.AsNoTracking()
            .Select(p => new { P = p, Usos = _db.ColetivaItens.Count(i => i.PerguntaId == p.PerguntaId) })
            .ToListAsync(ct);
        return new ColetivaAdminDto(cfg.Ativa, cfg.Moral, cfg.HorasParaResponder,
            perguntas.OrderBy(p => p.P.CriadaEm).ThenBy(p => p.P.Texto, StringComparer.CurrentCulture)
                .Select(p => new ColetivaPerguntaDto(p.P.PerguntaId, p.P.Situacao, p.P.Texto, p.P.Respostas, p.P.Ativa, p.Usos)).ToArray(),
            await MontarAsync(_db.Coletivas.Where(c => c.RespondidaEm != null).OrderByDescending(c => c.RespondidaEm).Take(RespondidasNoAdmin), true, ct));
    }

    public async Task SalvarConfigAsync(bool ativa, int moral, int horas, CancellationToken ct)
    {
        if (moral is < 0 or > 20) throw new InvalidOperationException("A moral vai de 0 a 20.");
        if (horas is < 1 or > 168) throw new InvalidOperationException("O prazo vai de 1 a 168 horas (7 dias).");
        await ConfigAsync(ct);
        var cfg = await _db.ColetivaConfigs.FirstAsync(ct);
        // Religou: os jogos do período desligado não abrem coletiva atrasada.
        if (ativa && !cfg.Ativa) cfg.Desde = Agora;
        (cfg.Ativa, cfg.Moral, cfg.HorasParaResponder) = (ativa, moral, horas);
        await _db.SaveChangesAsync(ct);
        _db.ChangeTracker.Clear();
    }

    public async Task SalvarPerguntaAsync(Guid? perguntaId, SituacaoColetiva situacao, string? texto, IReadOnlyList<string> respostas, bool ativa, CancellationToken ct)
    {
        var limpas = respostas.Select(r => r?.Trim() ?? "").Where(r => r.Length > 0).ToArray();
        if (Coletivas.Validar(situacao, texto, limpas) is { } erro) throw new InvalidOperationException(erro);

        ColetivaPergunta pergunta;
        if (perguntaId is Guid id)
        {
            pergunta = await _db.ColetivaPerguntas.FirstOrDefaultAsync(p => p.PerguntaId == id, ct)
                ?? throw new InvalidOperationException("Pergunta não encontrada.");
        }
        else
        {
            pergunta = new ColetivaPergunta { PerguntaId = Guid.NewGuid(), CriadaEm = Agora };
            _db.ColetivaPerguntas.Add(pergunta);
        }
        (pergunta.Situacao, pergunta.Texto, pergunta.Respostas, pergunta.Ativa) = (situacao, texto!.Trim(), limpas, ativa);
        await _db.SaveChangesAsync(ct);
        _db.ChangeTracker.Clear();
    }

    public async Task ExcluirPerguntaAsync(Guid perguntaId, CancellationToken ct) =>
        await _db.ColetivaPerguntas.Where(p => p.PerguntaId == perguntaId).ExecuteDeleteAsync(ct);

    public async Task OcultarAsync(Guid itemId, bool oculta, CancellationToken ct) =>
        await _db.ColetivaItens.Where(i => i.ItemId == itemId).ExecuteUpdateAsync(s => s.SetProperty(i => i.Oculta, oculta), ct);
}
