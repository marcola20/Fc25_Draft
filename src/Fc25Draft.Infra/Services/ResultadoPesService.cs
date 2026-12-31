using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Exceptions;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Importa o JSON de uma partida simulada no PES 2021. A partida é achada pelo par ordenado
/// mandante x visitante — único numa competição de pontos corridos, já que o returno inverte
/// o mando. Quando o par se repete em outra competição (Liga e Copa), vale o jogo ainda não
/// jogado com a data marcada mais perto de agora; nada encontrado ou empate nessa regra é erro.
/// Vale para Liga, Copa (grupos e mata-mata) e Supercopa, e também para os jogos fora das
/// rodadas normais (mini liga, jogos decisivos e playoff de acesso). Jogo que precisa de
/// vencedor e termina empatado fica em andamento para registrar os pênaltis na tela.
/// Reenviar o mesmo jogo substitui os eventos (idempotente).
/// </summary>
public partial class ResultadoPesService : IResultadoPesService
{
    private const string Casa = "casa";
    private const string Fora = "fora";

    // Rodadas sentinela (LigaAdminService / LigaTemporadaService).
    private const int NumeroMiniLiga = 0;
    private const int NumeroJogoDecisivo = -1;
    private const int NumeroPlayoffAcesso = -2;

    private readonly DraftDbContext _db;
    private readonly ILigaAdminService _ligaAdmin;
    private readonly TimeProvider _time;

    public ResultadoPesService(DraftDbContext db, ILigaAdminService ligaAdmin, TimeProvider? time = null)
    {
        _db = db;
        _ligaAdmin = ligaAdmin;
        _time = time ?? TimeProvider.System;
    }

    public async Task<ResultadoPesRespostaDto> ImportarAsync(
        ResultadoPesRequest request, string jsonBruto, Guid? partidaAnterior, bool simular, CancellationToken ct) =>
        (await ImportarAsync(request, jsonBruto, partidaAnterior, null, simular, ct)).Resposta;

    /// <param name="fixo">Jogo achado quando o resultado segurado foi enviado: vale ele, se ainda estiver aberto.</param>
    private async Task<(ResultadoPesRespostaDto Resposta, Alvo Alvo)> ImportarAsync(
        ResultadoPesRequest request, string jsonBruto, Guid? partidaAnterior, JogoFixo? fixo, bool simular, CancellationToken ct)
    {
        Validar(request);
        Alvo alvo;
        try
        {
            alvo = await AcharPartidaAsync(request, partidaAnterior, fixo, ct);
        }
        catch (ResultadoPesException ex) when (ex.Erro == ResultadoPesErro.NaoEncontrado)
        {
            // O playoff de acesso é jogo único e o mando do site é só de cadastro (Série A em casa):
            // simulado com o mando trocado no PES, os lados do JSON são invertidos para casar com ele.
            if (!await PlayoffComMandoTrocadoAsync(request, ct)) throw;
            jsonBruto = InverterMando(jsonBruto);
            request = System.Text.Json.JsonSerializer.Deserialize<ResultadoPesRequest>(jsonBruto)!;
            alvo = await AcharPartidaAsync(request, partidaAnterior, fixo, ct);
        }

        ResultadoPesRespostaDto resposta = null!;
        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            resposta = await GravarAsync(alvo, request, jsonBruto, simular, ct);
            if (simular)
                await tx.RollbackAsync(ct);
            else
                await tx.CommitAsync(ct);
        });

        // Simulação: o que ficou no change tracker foi desfeito no banco.
        if (simular) _db.ChangeTracker.Clear();
        return (resposta, alvo);
    }

    /// <summary>Existe playoff de acesso em aberto com o visitante do JSON como mandante no site?</summary>
    private async Task<bool> PlayoffComMandoTrocadoAsync(ResultadoPesRequest r, CancellationToken ct)
    {
        var playoffs = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.Rodada.Numero == NumeroPlayoffAcesso && p.Rodada.Liga.Tipo == TipoCompetition.Liga
                        && !_db.Ligas.Any(l => l.Tipo == TipoCompetition.Liga && l.Divisao != Divisao.Base
                                               && l.Temporada == p.Rodada.Liga.Temporada + 1))
            .Select(p => new { Casa = p.TimeCasa.TeamName, Fora = p.TimeFora.TeamName })
            .ToListAsync(ct);
        return playoffs.Any(p => NomesPes.MesmoTime(r.Fora!.Time!, p.Casa) && NomesPes.MesmoTime(r.Casa!.Time!, p.Fora));
    }

    /// <summary>Troca casa e fora no JSON do PES: placar, lado dos eventos, notas, estatísticas e jogadores.</summary>
    internal static string InverterMando(string json)
    {
        var raiz = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();

        static void Trocar(System.Text.Json.Nodes.JsonObject o)
        {
            var casa = o["casa"];
            var fora = o["fora"];
            o.Remove("casa");
            o.Remove("fora");
            o["casa"] = fora;
            o["fora"] = casa;
        }

        Trocar(raiz);
        if (raiz["eventos"] is System.Text.Json.Nodes.JsonArray eventos)
            foreach (var e in eventos.OfType<System.Text.Json.Nodes.JsonObject>())
                e["lado"] = (string?)e["lado"] switch { Casa => Fora, Fora => Casa, var outro => outro };
        if (raiz["notas"] is System.Text.Json.Nodes.JsonObject notas)
            Trocar(notas);
        if (raiz["jogadores"] is System.Text.Json.Nodes.JsonObject jogadores)
            Trocar(jogadores);
        if (raiz["estatisticas"] is System.Text.Json.Nodes.JsonObject estatisticas)
            foreach (var (_, valor) in estatisticas)
                if (valor is System.Text.Json.Nodes.JsonObject numeros) Trocar(numeros);

        return raiz.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    // ── Validação ─────────────────────────────────────────────────────────────

    private static readonly HashSet<string> TiposEvento = new()
    {
        "gol", "gol_contra", "cartao_amarelo", "cartao_vermelho", "substituicao"
    };

    private static void Validar(ResultadoPesRequest r)
    {
        if (!string.Equals(r.Status, "ok", StringComparison.OrdinalIgnoreCase))
            throw new ResultadoPesException(ResultadoPesErro.Invalido,
                $"O JSON está com status \"{r.Status ?? "vazio"}\": só é aceito \"ok\". Confira o vídeo e corrija o JSON antes de enviar.");

        if (string.IsNullOrWhiteSpace(r.Casa?.Time) || string.IsNullOrWhiteSpace(r.Fora?.Time))
            throw new ResultadoPesException(ResultadoPesErro.Invalido, "Faltam os nomes dos times.");

        if (r.Casa!.Gols is not int golsCasa || r.Fora!.Gols is not int golsFora || golsCasa < 0 || golsFora < 0)
            throw new ResultadoPesException(ResultadoPesErro.Invalido, "Placar ausente ou inválido.");

        var eventos = r.Eventos ?? Array.Empty<ResultadoPesEvento>();
        foreach (var e in eventos)
        {
            if (e.Lado is not (Casa or Fora))
                throw new ResultadoPesException(ResultadoPesErro.Invalido, $"Evento com lado inválido: \"{e.Lado}\".");
            if (e.Tipo is null || !TiposEvento.Contains(e.Tipo))
                throw new ResultadoPesException(ResultadoPesErro.Invalido, $"Evento com tipo inválido: \"{e.Tipo}\".");
        }

        // O placar é gravado pelo cabeçalho; os gols da linha do tempo precisam contar a mesma coisa.
        int GolsNosEventos(string lado) => eventos.Count(e => e.Lado == lado && e.Tipo is "gol" or "gol_contra");
        var (evCasa, evFora) = (GolsNosEventos(Casa), GolsNosEventos(Fora));
        if (evCasa != golsCasa || evFora != golsFora)
            throw new ResultadoPesException(ResultadoPesErro.Invalido,
                $"O placar é {golsCasa} x {golsFora}, mas os eventos têm {evCasa} x {evFora} gols.");
    }

    // ── Busca da partida ──────────────────────────────────────────────────────

    private enum CompeticaoDoVideo { Qualquer, Liga, Copa, Supercopa }

    /// <summary>
    /// O nome do vídeo diz a competição quando cita ("… ｜ Série A", "… Brasileirão CBFV",
    /// "… Copa", "… Supercopa"). Sem isso, um clássico da Série A que também é a Supercopa é ambíguo.
    /// </summary>
    private static CompeticaoDoVideo LerCompeticao(string? video)
    {
        var nome = NomesPes.Normalizar(video);
        if (nome.Contains("supercopa")) return CompeticaoDoVideo.Supercopa;
        if (nome.Contains("copa")) return CompeticaoDoVideo.Copa;
        if (nome.Contains("serie") || nome.Contains("brasileirao") || nome.Contains("liga de base"))
            return CompeticaoDoVideo.Liga;
        return CompeticaoDoVideo.Qualquer;
    }

    private static readonly string[] PalavrasDeJogoExtra =
        { "decisivo", "desempate", "mini liga", "miniliga", "playoff", "play off", "acesso", "quartas", "semi", "final" };

    /// <summary>O vídeo diz que é jogo fora das rodadas normais (desempate, mini liga, playoff, mata-mata)?</summary>
    private static bool VideoDeJogoExtra(string? video)
    {
        var nome = NomesPes.Normalizar(video);
        return PalavrasDeJogoExtra.Any(nome.Contains);
    }

    /// <summary>
    /// Partida candidata. <see cref="PartidaId"/> é nulo no jogo de mata-mata cuja partida ainda
    /// não foi criada (a importação cria). <see cref="Extra"/> = fora das rodadas normais.
    /// <see cref="DataHora"/> = data marcada da rodada (horário de Brasília), quando há.
    /// </summary>
    private sealed record Alvo(
        Guid? PartidaId, Guid? KnockoutJogoId, int Numero, bool Desempate,
        string Liga, TipoCompetition Tipo, Divisao? Divisao, bool Extra, string Onde,
        bool Encerrada, DateTime? DataHora);

    private static string OndeNaLiga(int numero, bool desempate) => numero switch
    {
        NumeroMiniLiga => "mini liga",
        NumeroJogoDecisivo => "jogo decisivo do título",
        NumeroPlayoffAcesso => "playoff de acesso",
        _ => desempate ? $"jogo decisivo (rodada {numero})" : $"rodada {numero}"
    };

    private static string OndeNoMataMata(FaseKnockout fase) => fase switch
    {
        FaseKnockout.QF1 or FaseKnockout.QF2 or FaseKnockout.QF3 or FaseKnockout.QF4 => "quartas de final",
        FaseKnockout.Semi1 or FaseKnockout.Semi2 => "semifinal",
        FaseKnockout.Final => "final",
        _ when FasesKnockout.EhPlayoff(fase) => "playoff da Copa",
        _ => "play-in"
    };

    private sealed record JogoFixo(Guid? PartidaId, Guid? KnockoutJogoId);

    private async Task<Alvo> AcharPartidaAsync(ResultadoPesRequest r, Guid? partidaAnterior, JogoFixo? fixo, CancellationToken ct)
    {
        var competicao = LerCompeticao(r.Video);
        Divisao? divisao = r.Serie?.Trim().ToUpperInvariant() switch
        {
            null or "" => null,
            "A" => Divisao.SerieA,
            "B" => Divisao.SerieB,
            "BASE" => Divisao.Base,
            _ => throw new ResultadoPesException(ResultadoPesErro.Invalido, $"Série inválida: \"{r.Serie}\".")
        };

        var times = await _db.Teams.AsNoTracking().Select(t => new { t.TeamId, t.TeamName }).ToListAsync(ct);
        Guid AcharTime(string nome, string lado)
        {
            var achados = times.Where(t => NomesPes.MesmoTime(nome, t.TeamName)).ToList();
            return achados.Count == 1
                ? achados[0].TeamId
                : throw new ResultadoPesException(ResultadoPesErro.NaoEncontrado,
                    $"Time da {lado} \"{nome}\" não existe no cadastro.");
        }
        var casaId = AcharTime(r.Casa!.Time!, Casa);
        var foraId = AcharTime(r.Fora!.Time!, Fora);

        // Partidas de competições não encerradas, de qualquer rodada, e os jogos de mata-mata
        // com os times definidos que ainda não têm partida criada. O playoff de acesso só é criado
        // com a Série A encerrada: vale até a temporada seguinte ser gerada.
        async Task<List<Alvo>> Buscar(Guid mandante, Guid visitante)
        {
            var partidas = await _db.LigaPartidas.AsNoTracking()
                .Where(p => p.TimeCasaId == mandante && p.TimeForaId == visitante
                            && (p.Rodada.Liga.Status != LigaStatus.Encerrada
                                || (p.Rodada.Numero == NumeroPlayoffAcesso
                                    && !_db.Ligas.Any(l => l.Tipo == TipoCompetition.Liga && l.Divisao != Divisao.Base
                                                           && l.Temporada == p.Rodada.Liga.Temporada + 1))))
                .Select(p => new { p.PartidaId, p.Status, p.Rodada.Numero, p.Rodada.Desempate, DataHora = p.DataHora ?? p.Rodada.DataHora, p.Rodada.Liga.Nome, p.Rodada.Liga.Tipo, p.Rodada.Liga.Divisao })
                .ToListAsync(ct);

            var ids = partidas.Select(p => p.PartidaId).ToList();
            var doMataMata = await _db.LigaKnockoutJogos.AsNoTracking()
                .Where(k => k.PartidaId != null && ids.Contains(k.PartidaId.Value))
                .Select(k => new { PartidaId = k.PartidaId!.Value, k.KnockoutJogoId, k.Fase })
                .ToDictionaryAsync(k => k.PartidaId, ct);

            var semPartida = await _db.LigaKnockoutJogos.AsNoTracking()
                .Where(k => k.TimeCasaId == mandante && k.TimeForaId == visitante
                            && k.PartidaId == null && k.VencedorId == null
                            && k.Liga.Status != LigaStatus.Encerrada)
                .Select(k => new { k.KnockoutJogoId, k.Fase, k.Liga.Nome, k.Liga.Tipo, k.Liga.Divisao })
                .ToListAsync(ct);

            var alvos = new List<Alvo>();
            foreach (var p in partidas)
            {
                var encerrada = p.Status == PartidaStatus.Encerrada;
                if (doMataMata.TryGetValue(p.PartidaId, out var ko))
                    alvos.Add(new Alvo(p.PartidaId, ko.KnockoutJogoId, p.Numero, p.Desempate, p.Nome, p.Tipo, p.Divisao, true,
                        OndeNoMataMata(ko.Fase), encerrada, p.DataHora));
                else if (p.Numero > 0 || p.Tipo == TipoCompetition.Liga)
                    // Na Copa a rodada 0 só tem partidas do mata-mata; sem jogo ligado, não é de ninguém.
                    alvos.Add(new Alvo(p.PartidaId, null, p.Numero, p.Desempate, p.Nome, p.Tipo, p.Divisao,
                        p.Numero <= 0 || p.Desempate, OndeNaLiga(p.Numero, p.Desempate), encerrada, p.DataHora));
            }
            alvos.AddRange(semPartida.Select(k =>
                new Alvo(null, k.KnockoutJogoId, 0, false, k.Nome, k.Tipo, k.Divisao, true, OndeNoMataMata(k.Fase), false, null)));

            return alvos
                .Where(a => competicao switch
                {
                    CompeticaoDoVideo.Liga => a.Tipo == TipoCompetition.Liga,
                    CompeticaoDoVideo.Copa => a.Tipo == TipoCompetition.Copa,
                    CompeticaoDoVideo.Supercopa => a.Tipo == TipoCompetition.Supercopa,
                    _ => true
                })
                // A série só filtra a Liga; Copa e Supercopa juntam as duas séries, e o playoff
                // (guardado na Série A) é entre um time de cada.
                .Where(a => divisao is null || a.Tipo != TipoCompetition.Liga || a.Divisao is null
                            || a.Divisao == divisao || a.Numero == NumeroPlayoffAcesso)
                .ToList();
        }

        var candidatos = await Buscar(casaId, foraId);
        var jogo = $"{r.Casa.Time} x {r.Fora!.Time}";
        var ondeSerie = divisao is null ? "" : $" ({LigaLabels.DivisaoNome(divisao.Value)})";

        if (candidatos.Count == 0)
        {
            var invertido = await Buscar(foraId, casaId);
            var dica = invertido.Count > 0
                ? $" Existe {r.Fora.Time} x {r.Casa.Time} ({invertido[0].Liga}, {invertido[0].Onde}): o mando está invertido?"
                : " Confira se as rodadas (ou o jogo do mata-mata) foram geradas e se a competição não está encerrada.";
            throw new ResultadoPesException(ResultadoPesErro.NaoEncontrado,
                $"Nenhuma partida aberta {jogo}{ondeSerie}.{dica}");
        }

        // Liberação de resultado segurado: fica no jogo achado quando ele foi enviado.
        if (fixo is not null && candidatos.FirstOrDefault(c =>
                (fixo.KnockoutJogoId is not null && c.KnockoutJogoId == fixo.KnockoutJogoId)
                || (fixo.PartidaId is not null && c.PartidaId == fixo.PartidaId)) is { } doEnvio)
            candidatos = [doEnvio];

        // Reenvio (JSON corrigido ou reextraído): fica na partida que recebeu o envio anterior,
        // mesmo já encerrada e mesmo havendo outra do mesmo par mais perto de agora. Só se for o
        // mesmo vídeo: o script anota pelo nome do arquivo, e o PES repete o nome ("Vasco vs
        // Cruzeiro") quando o par se enfrenta de novo em outra competição.
        if (candidatos.Count > 1 && candidatos.FirstOrDefault(c => partidaAnterior is not null && c.PartidaId == partidaAnterior) is { } anterior)
        {
            var doAnterior = await _db.LigaPartidaImportacoes.AsNoTracking()
                .Where(i => i.PartidaId == partidaAnterior)
                .Select(i => new { i.Video, i.Json })
                .FirstOrDefaultAsync(ct);
            if (doAnterior is not null && MesmoVideo(doAnterior.Video, GravadoEm(doAnterior.Json), r))
                candidatos = [anterior];
        }

        // Reenvio sem o id (o primeiro envio gravou, mas a resposta não chegou ao script): a
        // partida que já tem este vídeo. Sem isto ela, já encerrada, perderia para a do mesmo par
        // ainda não jogada na outra competição, e o jogo entraria nas duas.
        if (candidatos.Count > 1)
        {
            var ids = candidatos.Where(c => c.PartidaId is not null).Select(c => c.PartidaId!.Value).ToList();
            var importadas = await _db.LigaPartidaImportacoes.AsNoTracking()
                .Where(i => ids.Contains(i.PartidaId))
                .Select(i => new { i.PartidaId, i.Video, i.Json })
                .ToListAsync(ct);
            var comEsteVideo = importadas
                .Where(i => MesmoVideo(i.Video, GravadoEm(i.Json), r))
                .Select(i => i.PartidaId)
                .ToHashSet();
            if (comEsteVideo.Count == 1)
                candidatos = candidatos.Where(c => c.PartidaId is Guid id && comEsteVideo.Contains(id)).ToList();
        }

        // O mesmo par pode ter o jogo da rodada e um jogo extra (decisivo, mini liga, mata-mata):
        // o nome do vídeo diz se é extra; senão vale a rodada do JSON.
        if (candidatos.Count > 1)
        {
            var filtrados = VideoDeJogoExtra(r.Video)
                ? candidatos.Where(c => c.Extra).ToList()
                : r.Rodada is int numero
                    ? candidatos.Where(c => !c.Extra && c.Numero == numero).ToList()
                    : candidatos;
            if (filtrados.Count > 0) candidatos = filtrados;
        }

        // O par se repete em outra competição (Liga e Copa): vale o jogo ainda não jogado com a
        // data marcada mais perto de agora — é o que está sendo simulado.
        if (candidatos.Count > 1)
        {
            var abertos = candidatos.Where(c => !c.Encerrada).ToList();
            if (abertos.Count > 0) candidatos = abertos;

            var agora = HorarioDeBrasilia.Agora(_time);
            var porData = candidatos
                .Where(c => c.DataHora is not null)
                .Select(c => (Alvo: c, Distancia: (c.DataHora!.Value - agora).Duration()))
                .OrderBy(x => x.Distancia)
                .ToList();
            if (porData.Count == 1 || (porData.Count > 1 && porData[0].Distancia < porData[1].Distancia))
                candidatos = [porData[0].Alvo];
        }

        if (candidatos.Count > 1)
            throw new ResultadoPesException(ResultadoPesErro.Ambiguo,
                $"Mais de uma partida possível para {jogo}{ondeSerie} e nenhuma com data marcada mais perto de agora; "
                + "cite no nome do vídeo a competição (\"Série A\", \"Copa\", \"Supercopa\") "
                + "e, se for jogo decisivo, mini liga, playoff ou mata-mata, diga isso também (ou informe a rodada no JSON).",
                candidatos.Select(c => $"{c.Liga} · {c.Onde}" + (c.DataHora is DateTime d ? $" · {d:dd/MM HH:mm}" : "")).ToList());

        var achada = candidatos[0];
        if (r.Rodada is int rodada && achada.Tipo == TipoCompetition.Liga && !achada.Extra && rodada != achada.Numero)
            throw new ResultadoPesException(ResultadoPesErro.Ambiguo,
                $"A rodada não confere: o JSON diz rodada {rodada}, mas {jogo} é da rodada {achada.Numero} ({achada.Liga}).");

        return achada;
    }

    /// <summary>
    /// O JSON importado antes veio do mesmo vídeo? Pela data de gravação quando algum dos dois a tem:
    /// o nome se repete quando o par volta a se enfrentar ("Vasco vs Cruzeiro.mp4" na Copa e na Série A),
    /// então um JSON com data e outro sem são vídeos diferentes. Só quando nenhum tem data vale o nome.
    /// </summary>
    private static bool MesmoVideo(string? videoImportado, string? gravadoEmImportado, ResultadoPesRequest r) =>
        gravadoEmImportado is not null || r.GravadoEm is not null
            ? gravadoEmImportado == r.GravadoEm
            : !string.IsNullOrWhiteSpace(r.Video) && string.Equals(videoImportado, r.Video, StringComparison.OrdinalIgnoreCase);

    private static string? GravadoEm(string json)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("gravado_em", out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String
                ? v.GetString()
                : null;
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    // ── Gravação ──────────────────────────────────────────────────────────────

    private async Task<ResultadoPesRespostaDto> GravarAsync(
        Alvo alvo, ResultadoPesRequest r, string jsonBruto, bool simular, CancellationToken ct)
    {
        var agora = _time.GetUtcNow().UtcDateTime;

        // Jogo do mata-mata sem partida: cria como na tela (botão "Criar partida" do chaveamento).
        var partidaId = alvo.PartidaId
            ?? (await _ligaAdmin.CriarPartidaKnockoutAsync(alvo.KnockoutJogoId!.Value, ct)).PartidaId;
        var jogoKo = alvo.KnockoutJogoId is Guid koId
            ? await _db.LigaKnockoutJogos.FirstAsync(k => k.KnockoutJogoId == koId, ct)
            : null;

        var partida = await _db.LigaPartidas
            .Include(p => p.Rodada).ThenInclude(x => x.Liga)
            .Include(p => p.TimeCasa)
            .Include(p => p.TimeFora)
            .FirstAsync(p => p.PartidaId == partidaId, ct);
        var liga = partida.Rodada.Liga;

        // Correção de jogo já liberado: os pênaltis anotados à mão no envio anterior continuam.
        var jsonAnterior = await _db.LigaPartidaImportacoes.AsNoTracking()
            .Where(x => x.PartidaId == partidaId).Select(x => x.Json).FirstOrDefaultAsync(ct);
        if (jsonAnterior is not null && ManterPenaltisAnotados(jsonAnterior, jsonBruto) is { } comPenaltis)
        {
            jsonBruto = comPenaltis;
            r = System.Text.Json.JsonSerializer.Deserialize<ResultadoPesRequest>(jsonBruto)!;
        }

        var timeDoLado = new Dictionary<string, Team> { [Casa] = partida.TimeCasa, [Fora] = partida.TimeFora };
        var elenco = new Dictionary<string, List<NomesPes.Candidato>>
        {
            [Casa] = await CandidatosAsync(partida.TimeCasaId, liga.LigaId, ct),
            [Fora] = await CandidatosAsync(partida.TimeForaId, liga.LigaId, ct),
        };
        static string Outro(string lado) => lado == Casa ? Fora : Casa;

        var naoIdentificados = new List<ResultadoPesNaoIdentificadoDto>();
        var avisos = new List<string>();

        // Quem estava suspenso para este jogo (pelos cartões dos jogos anteriores).
        var suspensosNoJogo = (await DisciplinaDaCompeticao.CalcularAsync(_db, liga.LigaId, ct))?.Suspensoes
            .Where(s => s.PartidaCumprida == partidaId)
            .ToList() ?? [];

        // Números de cada jogador (registro individual do PES), casados já aqui: também desempatam homônimos
        // nos eventos (o Vitória tem dois "Paulinho"; o registro separa os dois pela camisa das notas).
        var timeIdDoLado = new Dictionary<string, Guid> { [Casa] = partida.TimeCasaId, [Fora] = partida.TimeForaId };
        var numerosDoJogo = CasarEstatisticas(partidaId, r, elenco, timeIdDoLado);

        int? Casar(string ladoDoElenco, string? nome, string papel, int? minuto)
        {
            var c = NomesPes.Casar(nome, elenco[ladoDoElenco]);
            if (c.Id is null && c.Empatados is { Count: > 1 } empatados
                && DesempatarPeloRegistro(empatados, papel, numerosDoJogo, timeIdDoLado[ladoDoElenco]) is int pelosNumeros)
                return pelosNumeros;
            if (c.Id is null)
                naoIdentificados.Add(new ResultadoPesNaoIdentificadoDto(
                    ladoDoElenco, timeDoLado[ladoDoElenco].TeamName, nome, papel, minuto, c.Motivo!));
            return c.Id;
        }

        // Eventos: a importação é a verdade do jogo — apaga os anteriores e grava os do JSON.
        _db.LigaEventos.RemoveRange(await _db.LigaEventos.Where(e => e.PartidaId == partidaId).ToListAsync(ct));

        var novos = new List<LigaEventoPartida>();
        void Adicionar(TipoEvento tipo, string lado, int jogadorId, int? minuto, int? assistenteId = null, int? saiuId = null) =>
            novos.Add(new LigaEventoPartida
            {
                EventoId = Guid.NewGuid(),
                PartidaId = partidaId,
                Tipo = tipo,
                TimeId = timeDoLado[lado].TeamId,
                JogadorId = jogadorId,
                AssistenteId = assistenteId,
                JogadorSaiuId = saiuId,
                Minuto = minuto,
                // Milissegundos a mais mantêm a ordem da linha do tempo no mesmo minuto.
                CriadoEm = agora.AddMilliseconds(novos.Count)
            });

        var entraram = new Dictionary<string, HashSet<int>> { [Casa] = new(), [Fora] = new() };
        var nomesQueEntraram = new Dictionary<string, HashSet<string>> { [Casa] = new(), [Fora] = new() };

        foreach (var e in r.Eventos ?? Array.Empty<ResultadoPesEvento>())
        {
            var lado = e.Lado!;
            int? minuto = e.Minuto is >= 1 and <= 130 ? e.Minuto : null;

            switch (e.Tipo)
            {
                case "gol":
                    // Gol sem autor identificado conta no placar, mas não entra na artilharia.
                    if (Casar(lado, e.Jogador, "gol", minuto) is int autor)
                    {
                        var assistente = e.Assistencia is null ? null : Casar(lado, e.Assistencia, "assistencia", minuto);
                        Adicionar(TipoEvento.Gol, lado, autor, minuto, assistenteId: assistente == autor ? null : assistente);
                    }
                    break;

                case "gol_contra":
                    // Lado = quem ganha o gol; o autor é do time adversário (mesma regra da tela).
                    if (Casar(Outro(lado), e.Jogador, "gol_contra", minuto) is int contra)
                        Adicionar(TipoEvento.GolContra, lado, contra, minuto);
                    break;

                case "cartao_amarelo":
                case "cartao_vermelho":
                    if (Casar(lado, e.Jogador, e.Tipo, minuto) is int punido)
                        Adicionar(e.Tipo == "cartao_amarelo" ? TipoEvento.CartaoAmarelo : TipoEvento.CartaoVermelho,
                            lado, punido, minuto);
                    break;

                case "substituicao":
                    nomesQueEntraram[lado].Add(NomesPes.Normalizar(e.Entrou));
                    var entrou = Casar(lado, e.Entrou, "entrou", minuto);
                    var saiu = e.Saiu is null ? null : Casar(lado, e.Saiu, "saiu", minuto);
                    if (entrou is int idEntrou)
                    {
                        entraram[lado].Add(idEntrou);
                        Adicionar(TipoEvento.Substituicao, lado, idEntrou, minuto, saiuId: saiu == idEntrou ? null : saiu);
                    }
                    break;
            }
        }
        _db.LigaEventos.AddRange(novos);

        // Retrato da escalação (contador de jogos): titulares pelas notas do PES quando os 11
        // foram identificados; senão fica o retrato que já havia, ou a escalação ativa do time.
        var retratoAtual = await _db.LigaEscalacoes.Where(x => x.PartidaId == partidaId).ToListAsync(ct);
        var titularesDasNotas = true;
        foreach (var lado in new[] { Casa, Fora })
        {
            var time = timeDoLado[lado];
            var notas = (lado == Casa ? r.Notas?.Casa : r.Notas?.Fora) ?? Array.Empty<ResultadoPesNota>();
            var titulares = new List<int>();
            var faltou = false;
            var casadas = NomesPes.CasarLista(LeiturasDasNotas(r, lado), elenco[lado]);
            for (var i = 0; i < notas.Count; i++)
            {
                var n = notas[i];
                // Reserva que entrou pode aparecer nas notas: não é titular.
                if (nomesQueEntraram[lado].Contains(NomesPes.Normalizar(n.Jogador))) continue;
                if (casadas[i].Id is int id)
                {
                    if (!entraram[lado].Contains(id) && !titulares.Contains(id)) titulares.Add(id);
                }
                else
                {
                    naoIdentificados.Add(new ResultadoPesNaoIdentificadoDto(
                        lado, time.TeamName, n.Jogador, "titular", null, casadas[i].Motivo!));
                    faltou = true;
                }
            }

            var doTime = retratoAtual.Where(x => x.TimeId == time.TeamId).ToList();
            if (!faltou && titulares.Count == 11)
            {
                // As notas não dizem a posição: quem era titular na escalação do time fica no lugar dela (para o
                // campo desenhado); o resto aparece pela posição natural.
                var lugares = (await EscalacaoPartidaLoader.EscalacaoAtivaAsync(_db, new[] { time.TeamId }, ct, partidaId))
                    .Where(l => l.Titular && l.SlotCode is not null)
                    .ToDictionary(l => l.JogadorId, l => l.SlotCode);
                _db.LigaEscalacoes.RemoveRange(doTime);
                _db.LigaEscalacoes.AddRange(titulares.Select((id, i) => new LigaEscalacaoPartida
                {
                    Id = Guid.NewGuid(), PartidaId = partidaId, TimeId = time.TeamId, JogadorId = id, Titular = true, Ordem = i,
                    SlotCode = lugares.GetValueOrDefault(id)
                }));
                continue;
            }

            titularesDasNotas = false;
            if (doTime.Count > 0)
            {
                avisos.Add($"{time.TeamName}: titulares das notas incompletos ({titulares.Count} de 11 identificados); mantido o retrato de escalação que já existia.");
                continue;
            }
            if (liga.Divisao == Divisao.Base)
            {
                // Liga de base: o time não tem escalação no site; valem os titulares do elenco da base (o sorteio).
                avisos.Add($"{time.TeamName}: titulares das notas incompletos ({titulares.Count} de 11 identificados); usados os titulares do elenco da base.");
                var daBase = await _db.LigaBaseJogadores.AsNoTracking()
                    .Where(j => j.LigaId == liga.LigaId && j.TimeId == time.TeamId && j.Titular && j.Jogador.InativoEm == null)
                    .OrderBy(j => j.Ordem)
                    .Select(j => j.PlayerId)
                    .ToListAsync(ct);
                _db.LigaEscalacoes.AddRange(daBase.Select((id, i) => new LigaEscalacaoPartida
                {
                    Id = Guid.NewGuid(), PartidaId = partidaId, TimeId = time.TeamId, JogadorId = id, Titular = true, Ordem = i
                }));
                continue;
            }
            avisos.Add($"{time.TeamName}: titulares das notas incompletos ({titulares.Count} de 11 identificados); usada a escalação ativa do time.");
            var ativa = await EscalacaoPartidaLoader.EscalacaoAtivaAsync(_db, new[] { time.TeamId }, ct, partidaId);
            _db.LigaEscalacoes.AddRange(ativa.Select(l => new LigaEscalacaoPartida
            {
                Id = Guid.NewGuid(), PartidaId = partidaId, TimeId = l.TimeId, JogadorId = l.JogadorId, Titular = l.Titular, Ordem = l.Ordem,
                SlotCode = l.SlotCode
            }));
        }

        // Notas do PES por jogador (titulares e quem entrou): substituem as que havia.
        _db.LigaNotasJogadores.RemoveRange(await _db.LigaNotasJogadores.Where(x => x.PartidaId == partidaId).ToListAsync(ct));
        var notasDoJogo = CasarNotas(partidaId, r, elenco,
            new Dictionary<string, Guid> { [Casa] = partida.TimeCasaId, [Fora] = partida.TimeForaId });
        _db.LigaNotasJogadores.AddRange(notasDoJogo);

        // Números de cada jogador (registro individual do PES): substituem os que havia. JSON sem
        // "jogadores" (vídeo sem as fotos) apaga, como faz com as notas: o envio é a verdade do jogo.
        _db.LigaEstatisticasJogadores.RemoveRange(
            await _db.LigaEstatisticasJogadores.Where(x => x.PartidaId == partidaId).ToListAsync(ct));
        _db.LigaEstatisticasJogadores.AddRange(numerosDoJogo);
        foreach (var lado in new[] { Casa, Fora })
        {
            var timeId = timeDoLado[lado].TeamId;
            foreach (var semDono in numerosDoJogo.Where(x => x.TimeId == timeId && x.JogadorId is null))
            {
                // O mesmo nome já pode ter sido avisado pelos eventos ou pelas notas.
                var chave = NomesPes.Normalizar(semDono.NomePes);
                if (naoIdentificados.Any(n => n.Lado == lado && NomesPes.Normalizar(n.Nome) == chave)) continue;
                var motivo = NomesPes.Casar(semDono.NomePes, elenco[lado]).Motivo ?? "aparece duas vezes na lista de jogadores";
                naoIdentificados.Add(new ResultadoPesNaoIdentificadoDto(
                    lado, timeDoLado[lado].TeamName, semDono.NomePes, "estatisticas", null, motivo));
            }
        }

        var emCampo = notasDoJogo.Select(n => n.JogadorId).Concat(novos.Select(e => e.JogadorId)).ToHashSet();
        foreach (var s in suspensosNoJogo.Where(s => emCampo.Contains(s.JogadorId)))
            avisos.Add($"{s.JogadorNome} ({s.TimeNome}) estava suspenso para este jogo ({s.Motivo} em {s.JogoDoCartao}) e entrou em campo.");

        // Placar e situação da partida.
        partida.GolsCasa = r.Casa!.Gols!.Value;
        partida.GolsFora = r.Fora!.Gols!.Value;
        partida.IsWO = false;
        partida.IniciadaEm ??= agora;

        // Jogo único que precisa de vencedor: Supercopa, mata-mata, jogos decisivos e playoff de acesso
        // (que é rodada de desempate). A mini liga é por pontos e aceita empate.
        var rodadaDaPartida = partida.Rodada;
        var precisaDeVencedor = liga.Tipo == TipoCompetition.Supercopa || jogoKo is not null
                                || rodadaDaPartida.Desempate || rodadaDaPartida.Numero == NumeroJogoDecisivo;

        var empate = partida.GolsCasa == partida.GolsFora;
        if (!precisaDeVencedor || !empate)
        {
            partida.TemPenaltis = false;
            partida.PenaltisVencedorId = null;
        }

        // Mata-mata já decidido (reenvio): o placar novo não pode trocar quem avançou.
        if (jogoKo?.VencedorId is Guid jaAvancou)
        {
            Guid? vencedorAgora = !empate ? (partida.GolsCasa > partida.GolsFora ? partida.TimeCasaId : partida.TimeForaId)
                : partida.TemPenaltis ? partida.PenaltisVencedorId : null;
            if (vencedorAgora != jaAvancou)
                throw new ResultadoPesException(ResultadoPesErro.Invalido,
                    $"{liga.Nome} · {alvo.Onde}: o jogo já foi decidido e o vencedor avançou no chaveamento; " +
                    "o placar do JSON muda o vencedor. Corrija o mata-mata na tela.");
        }

        if (precisaDeVencedor && empate && !partida.TemPenaltis)
        {
            // O JSON não traz pênaltis: a partida fica em andamento para registrar o vencedor na tela.
            partida.Status = PartidaStatus.EmAndamento;
            partida.EncerradaEm = null;
            avisos.Add(jogoKo is not null
                ? $"{liga.Nome} · {alvo.Onde}: jogo empatado. Registre o vencedor dos pênaltis no mata-mata (tela da liga) para encerrar e avançar o vencedor."
                : $"{liga.Nome} · {alvo.Onde}: jogo empatado. Registre o vencedor dos pênaltis na tela da liga para encerrar a partida.");
        }
        else
        {
            partida.Status = PartidaStatus.Encerrada;
            // Reimportar não muda a data do jogo (o Plantão ordena por ela).
            partida.EncerradaEm ??= agora;
        }

        var importacao = await _db.LigaPartidaImportacoes.FirstOrDefaultAsync(x => x.PartidaId == partidaId, ct);
        var situacao = importacao is null ? "criado" : "atualizado";
        if (importacao is null)
        {
            importacao = new LigaPartidaImportacao { PartidaId = partidaId, ImportadoEm = agora };
            _db.LigaPartidaImportacoes.Add(importacao);
        }
        importacao.Video = r.Video is { Length: > 500 } v ? v[..500] : r.Video;
        importacao.Json = jsonBruto;
        importacao.AtualizadoEm = agora;

        await _db.SaveChangesAsync(ct);

        // Com o registro individual, a nota oficial é a da liga (substitui a do PES gravada acima).
        if (numerosDoJogo.Count > 0)
            await NotasOficiais.AtualizarAsync(_db, x => x.PartidaId == partidaId, ct);

        await _ligaAdmin.RecalcularClassificacaoAsync(partida.RodadaId, ct);

        if (partida.Status == PartidaStatus.Encerrada)
        {
            if (jogoKo is { VencedorId: null })
            {
                // Mesmo caminho do "Encerrar" do chaveamento: grava o vencedor e avança no mata-mata.
                await _ligaAdmin.EncerrarKnockoutJogoAsync(jogoKo.KnockoutJogoId, new LigaEncerrarKnockoutRequest(false, null), ct);
                avisos.Add($"{liga.Nome} · {alvo.Onde}: vencedor avançou no chaveamento.");
            }
            else if (liga.Tipo == TipoCompetition.Liga && rodadaDaPartida.Numero == NumeroJogoDecisivo)
                avisos.Add("Jogo decisivo do título encerrado: defina o campeão na tela da liga.");
            else if (liga.Tipo == TipoCompetition.Liga && rodadaDaPartida.Numero == NumeroMiniLiga)
                avisos.Add("Jogo da mini liga do título: quando todos terminarem, conclua a mini liga na tela da liga.");
        }

        return new ResultadoPesRespostaDto(
            partidaId, liga.Nome, partida.Rodada.Numero,
            partida.TimeCasa.TeamName, partida.TimeFora.TeamName,
            partida.GolsCasa, partida.GolsFora,
            situacao, simular, partida.Status.ToString(), novos.Count, titularesDasNotas,
            naoIdentificados, avisos);
    }

    public async Task<int> ReprocessarNotasAsync(bool somenteSemNotas, CancellationToken ct)
    {
        var importacoes = await _db.LigaPartidaImportacoes.AsNoTracking()
            .Where(i => !somenteSemNotas || !_db.LigaNotasJogadores.Any(n => n.PartidaId == i.PartidaId))
            // Com o registro individual a nota oficial é a da liga (NotasOficiais): a do PES não volta.
            .Where(i => !_db.LigaEstatisticasJogadores.Any(x => x.PartidaId == i.PartidaId))
            .Select(i => new { i.PartidaId, i.Json, i.Partida.TimeCasaId, i.Partida.TimeForaId, i.Partida.Rodada.LigaId })
            .ToListAsync(ct);

        var gravadas = 0;
        foreach (var imp in importacoes)
        {
            ResultadoPesRequest? r;
            try { r = System.Text.Json.JsonSerializer.Deserialize<ResultadoPesRequest>(imp.Json); }
            catch (System.Text.Json.JsonException) { continue; }
            if (r?.Notas is null) continue;

            var elenco = new Dictionary<string, List<NomesPes.Candidato>>
            {
                [Casa] = await CandidatosAsync(imp.TimeCasaId, imp.LigaId, ct),
                [Fora] = await CandidatosAsync(imp.TimeForaId, imp.LigaId, ct),
            };
            var notas = CasarNotas(imp.PartidaId, r, elenco,
                new Dictionary<string, Guid> { [Casa] = imp.TimeCasaId, [Fora] = imp.TimeForaId });

            _db.LigaNotasJogadores.RemoveRange(await _db.LigaNotasJogadores.Where(x => x.PartidaId == imp.PartidaId).ToListAsync(ct));
            _db.LigaNotasJogadores.AddRange(notas);
            await _db.SaveChangesAsync(ct);
            gravadas += notas.Count;
        }

        return gravadas;
    }

    public async Task<int> ReprocessarEstatisticasAsync(bool somenteSemEstatisticas, CancellationToken ct)
    {
        // Só as importações cujo JSON tem a lista de jogadores (o jsonb deixa o Postgres filtrar).
        var importacoes = await _db.LigaPartidaImportacoes
            .FromSql($"""SELECT * FROM "LigaPartidaImportacoes" WHERE jsonb_typeof("Json" -> 'jogadores') = 'object'""")
            .AsNoTracking()
            .Where(i => !somenteSemEstatisticas || !_db.LigaEstatisticasJogadores.Any(n => n.PartidaId == i.PartidaId))
            .Select(i => new { i.PartidaId, i.Json, i.Partida.TimeCasaId, i.Partida.TimeForaId, i.Partida.Rodada.LigaId })
            .ToListAsync(ct);

        var gravadas = 0;
        foreach (var imp in importacoes)
        {
            ResultadoPesRequest? r;
            try { r = System.Text.Json.JsonSerializer.Deserialize<ResultadoPesRequest>(imp.Json); }
            catch (System.Text.Json.JsonException) { continue; }
            if (r?.Jogadores is null) continue;

            var elenco = new Dictionary<string, List<NomesPes.Candidato>>
            {
                [Casa] = await CandidatosAsync(imp.TimeCasaId, imp.LigaId, ct),
                [Fora] = await CandidatosAsync(imp.TimeForaId, imp.LigaId, ct),
            };
            var numeros = CasarEstatisticas(imp.PartidaId, r, elenco,
                new Dictionary<string, Guid> { [Casa] = imp.TimeCasaId, [Fora] = imp.TimeForaId });

            _db.LigaEstatisticasJogadores.RemoveRange(
                await _db.LigaEstatisticasJogadores.Where(x => x.PartidaId == imp.PartidaId).ToListAsync(ct));
            _db.LigaEstatisticasJogadores.AddRange(numeros);
            await _db.SaveChangesAsync(ct);
            await NotasOficiais.AtualizarAsync(_db, x => x.PartidaId == imp.PartidaId, ct);
            gravadas += numeros.Count;
        }

        return gravadas;
    }

    public Task<int> AtualizarNotasOficiaisAsync(CancellationToken ct) =>
        NotasOficiais.AtualizarAsync(_db, x => true, ct);

    /// <summary>
    /// Homônimos num evento (a linha do tempo do PES só traz o nome), pelo registro individual do jogo: num gol
    /// ou numa assistência, o único dos empatados que tem gol (ou assistência) lá; em qualquer evento, o único
    /// dos empatados que jogou (cartão do "Paulinho" do Vitória contra o Sport: só o camisa 8 estava em campo).
    /// Nenhum ou mais de um: null.
    /// </summary>
    internal static int? DesempatarPeloRegistro(IReadOnlyList<int> empatados, string papel,
        IReadOnlyList<LigaEstatisticaJogador> numerosDoJogo, Guid timeId)
    {
        var doJogo = numerosDoJogo
            .Where(n => n.TimeId == timeId && n.JogadorId is int id && empatados.Contains(id))
            .ToList();
        static int? Unico(IEnumerable<LigaEstatisticaJogador> numeros)
        {
            var ids = numeros.Select(n => n.JogadorId!.Value).Distinct().ToList();
            return ids.Count == 1 ? ids[0] : null;
        }

        Func<LigaEstatisticaJogador, bool>? fez = papel switch
        {
            "gol" => n => n.Gols > 0,
            "assistencia" => n => n.Assistencias > 0,
            _ => null
        };
        if (fez is not null && Unico(doJogo.Where(fez)) is int quemFez)
            return quemFez;
        return Unico(doJogo);
    }

    /// <summary>
    /// Números de cada jogador do JSON ("jogadores"), casados com o cadastro como as notas. Quem não casa
    /// (ou casa com alguém que já apareceu na lista) fica sem <c>JogadorId</c>, mas com o nome do PES:
    /// o número continua servindo para calibrar a nota.
    /// </summary>
    internal static List<LigaEstatisticaJogador> CasarEstatisticas(
        Guid partidaId, ResultadoPesRequest r,
        IReadOnlyDictionary<string, List<NomesPes.Candidato>> elenco,
        IReadOnlyDictionary<string, Guid> timeDoLado)
    {
        static int? Inteiro(double? v) => v is double d && d >= 0 && d < 100_000 ? (int)Math.Round(d) : null;
        static decimal? Decimal1(double? v, decimal maximo) =>
            v is double d && d >= 0 && d <= (double)maximo ? Math.Round((decimal)d, 1) : null;
        static string? Curto(string? texto, int max)
        {
            var t = texto?.Trim();
            return string.IsNullOrEmpty(t) ? null : t.Length > max ? t[..max] : t;
        }

        var lista = new List<LigaEstatisticaJogador>();
        foreach (var lado in new[] { Casa, Fora })
        {
            var ordem = 0;
            var usados = new HashSet<int>();
            var doLado = ((lado == Casa ? r.Jogadores?.Casa : r.Jogadores?.Fora) ?? Array.Empty<ResultadoPesJogador>())
                .Where(j => j is not null && Curto(j.Jogador, 100) is not null)
                .ToList();
            var casadas = NomesPes.CasarLista(LeiturasDosJogadores(r, lado, doLado, j => Curto(j.Jogador, 100)), elenco[lado]);
            for (var i = 0; i < doLado.Count; i++)
            {
                var j = doLado[i];
                var nome = Curto(j.Jogador, 100)!;
                int? jogadorId = casadas[i].Id is int id && usados.Add(id) ? id : null;

                lista.Add(new LigaEstatisticaJogador
                {
                    Id = Guid.NewGuid(),
                    PartidaId = partidaId,
                    TimeId = timeDoLado[lado],
                    JogadorId = jogadorId,
                    NomePes = nome,
                    Ordem = ordem++,
                    Posicao = Curto(j.Posicao, 5)?.ToUpperInvariant(),
                    Grupo = Curto(j.Grupo, 10)?.ToLowerInvariant(),
                    NotaPes = Decimal1(j.Nota, 10m),
                    MelhorEmCampo = j.MelhorEmCampo == true,
                    Minutos = Inteiro(j.Minutos),
                    Gols = Inteiro(j.Gols),
                    GolsDePenalti = Inteiro(j.GolsDePenalti),
                    GolsDeFalta = Inteiro(j.GolsDeFalta),
                    Assistencias = Inteiro(j.Assistencias),
                    Chutes = Inteiro(j.Chutes),
                    ChutesAGol = Inteiro(j.ChutesAGol),
                    Passes = Inteiro(j.Passes),
                    PassesCertos = Inteiro(j.PassesCertos),
                    Cruzamentos = Inteiro(j.Cruzamentos),
                    Faltas = Inteiro(j.Faltas),
                    Impedimentos = Inteiro(j.Impedimentos),
                    CobrancasDeFalta = Inteiro(j.CobrancasDeFalta),
                    Escanteios = Inteiro(j.Escanteios),
                    Interceptacoes = Inteiro(j.Interceptacoes),
                    Toques = Inteiro(j.Toques),
                    DistanciaDeDrible = Decimal1(j.DistanciaDeDrible, 999_999m),
                    VelocidadeMedia = Decimal1(j.VelocidadeMedia, 999m),
                    Desarmes = Inteiro(j.Desarmes),
                    DesarmesCertos = Inteiro(j.DesarmesCertos),
                    Afastamentos = Inteiro(j.Afastamentos),
                    ChutesSofridos = Inteiro(j.ChutesSofridos),
                    ChutesSofridosAGol = Inteiro(j.ChutesSofridosAGol),
                    Defesas = Inteiro(j.Defesas),
                    PenaltisPerdidos = Inteiro(j.PenaltisPerdidos),
                    PenaltisDefendidos = Inteiro(j.PenaltisDefendidos),
                });
            }
        }
        return lista;
    }

    /// <summary>
    /// Notas do JSON casadas com quem podia estar em campo (o mesmo critério dos eventos). Nome que não
    /// casa com segurança fica sem nota; quem não casou já aparece nos avisos da importação.
    /// </summary>
    private static List<LigaNotaJogador> CasarNotas(
        Guid partidaId, ResultadoPesRequest r,
        IReadOnlyDictionary<string, List<NomesPes.Candidato>> elenco,
        IReadOnlyDictionary<string, Guid> timeDoLado)
    {
        var notas = new List<LigaNotaJogador>();
        foreach (var lado in new[] { Casa, Fora })
        {
            var doLado = (lado == Casa ? r.Notas?.Casa : r.Notas?.Fora) ?? Array.Empty<ResultadoPesNota>();
            var casadas = NomesPes.CasarLista(LeiturasDasNotas(r, lado), elenco[lado]);
            for (var i = 0; i < doLado.Count; i++)
            {
                var n = doLado[i];
                if (n.Nota is not double nota || nota is < 0 or > 10) continue;
                if (casadas[i].Id is not int jogadorId) continue;
                if (notas.Any(x => x.JogadorId == jogadorId)) continue;

                notas.Add(new LigaNotaJogador
                {
                    PartidaId = partidaId,
                    JogadorId = jogadorId,
                    TimeId = timeDoLado[lado],
                    Nota = Math.Round((decimal)nota, 1),
                    MelhorEmCampo = n.MelhorEmCampo == true
                });
            }
        }
        return notas;
    }

    /// <summary>
    /// As notas de um lado como leituras para o <see cref="NomesPes.CasarLista"/>: nome, camisa e a posição em
    /// campo, que vem do registro individual. As duas listas do PES seguem a mesma ordem (a da escalação), então
    /// o k-ésimo "Paulinho" das notas é o k-ésimo "Paulinho" dos jogadores; só usa a posição quando o nome
    /// aparece o mesmo número de vezes nas duas.
    /// </summary>
    private static List<NomesPes.Leitura> LeiturasDasNotas(ResultadoPesRequest r, string lado)
    {
        var notas = (lado == Casa ? r.Notas?.Casa : r.Notas?.Fora) ?? Array.Empty<ResultadoPesNota>();
        var posicoes = (((lado == Casa ? r.Jogadores?.Casa : r.Jogadores?.Fora) ?? Array.Empty<ResultadoPesJogador>())
                .Where(j => j is not null))
            .GroupBy(j => NomesPes.Normalizar(j.Jogador))
            .ToDictionary(g => g.Key, g => g.Select(j => j.Posicao).ToList());
        var quantas = notas.GroupBy(n => NomesPes.Normalizar(n.Jogador)).ToDictionary(g => g.Key, g => g.Count());
        var vistas = new Dictionary<string, int>();

        var leituras = new List<NomesPes.Leitura>();
        foreach (var n in notas)
        {
            var chave = NomesPes.Normalizar(n.Jogador);
            var k = vistas[chave] = vistas.GetValueOrDefault(chave) + 1;
            var posicao = posicoes.TryGetValue(chave, out var lista) && lista.Count == quantas[chave] ? lista[k - 1] : null;
            leituras.Add(new NomesPes.Leitura(n.Jogador, n.Numero, posicao));
        }
        return leituras;
    }

    /// <summary>
    /// O registro individual de um lado como leituras para o <see cref="NomesPes.CasarLista"/>: nome, posição em
    /// campo e a camisa, que vem das notas (o registro não mostra camisa). Sem ela, homônimo só se separava pela
    /// posição, e posição em campo nem sempre é a do cadastro: o "Paulinho" camisa 8 do Vitória (MLG no cadastro)
    /// jogou de VOL e ficou "ambíguo: Paulinho, Paulinho" nas estatísticas, casado nas notas pela camisa. Mesma
    /// regra do <see cref="LeiturasDasNotas"/>: o k-ésimo homônimo de uma lista é o k-ésimo da outra, só quando o
    /// nome aparece o mesmo número de vezes nas duas.
    /// </summary>
    private static List<NomesPes.Leitura> LeiturasDosJogadores(
        ResultadoPesRequest r, string lado, IReadOnlyList<ResultadoPesJogador> jogadores, Func<ResultadoPesJogador, string?> nome)
    {
        var camisas = ((lado == Casa ? r.Notas?.Casa : r.Notas?.Fora) ?? Array.Empty<ResultadoPesNota>())
            .Where(n => n is not null)
            .GroupBy(n => NomesPes.Normalizar(n.Jogador))
            .ToDictionary(g => g.Key, g => g.Select(n => n.Numero).ToList());
        var quantas = jogadores.GroupBy(j => NomesPes.Normalizar(j.Jogador)).ToDictionary(g => g.Key, g => g.Count());
        var vistas = new Dictionary<string, int>();

        var leituras = new List<NomesPes.Leitura>();
        foreach (var j in jogadores)
        {
            var chave = NomesPes.Normalizar(j.Jogador);
            var k = vistas[chave] = vistas.GetValueOrDefault(chave) + 1;
            var camisa = camisas.TryGetValue(chave, out var lista) && lista.Count == quantas[chave] ? lista[k - 1] : null;
            leituras.Add(new NomesPes.Leitura(nome(j), camisa, j.Posicao));
        }
        return leituras;
    }

    /// <summary>
    /// Quem pode ser do time naquele jogo: o elenco atual e quem já atuou pelo time nesta
    /// competição (o PES grava jogo antigo com o elenco da época; o jogador pode ter saído).
    /// Na liga de base o elenco é o da competição (<see cref="LigaBaseJogador"/>), que é o de quando
    /// a liga foi montada, mais quem entrou na academia depois e quem desceu do clube para a base.
    /// </summary>
    private async Task<List<NomesPes.Candidato>> CandidatosAsync(Guid timeId, Guid ligaId, CancellationToken ct)
    {
        var ids = new HashSet<int>(await _db.TeamRosters.AsNoTracking()
            .Where(x => x.TeamId == timeId).Select(x => x.PlayerId).ToListAsync(ct));
        // Atletas de academia que subiram para este clube (sobe e desce), mesmo que já tenham voltado.
        ids.UnionWith(await _db.AcademiaCessoes.AsNoTracking()
            .Where(c => c.TimeId == timeId && c.Tipo == TipoCessaoAcademia.Subida).Select(c => c.PlayerId).ToListAsync(ct));
        ids.UnionWith(await _db.LigaBaseJogadores.AsNoTracking()
            .Where(x => x.TimeId == timeId && x.LigaId == ligaId).Select(x => x.PlayerId).ToListAsync(ct));
        // Time da base de uma academia: atletas dela e quem desceu do clube, mesmo que já tenham saído ou voltado.
        ids.UnionWith(await _db.AcademiaVinculos.AsNoTracking()
            .Where(v => v.Academia.TimeBaseId == timeId).Select(v => v.PlayerId).ToListAsync(ct));
        ids.UnionWith(await _db.AcademiaCessoes.AsNoTracking()
            .Where(c => c.Academia.TimeBaseId == timeId && c.Tipo == TipoCessaoAcademia.Descida).Select(c => c.PlayerId).ToListAsync(ct));

        var eventos = await _db.LigaEventos.AsNoTracking()
            .Where(e => e.TimeId == timeId && e.Partida.Rodada.LigaId == ligaId)
            .Select(e => new { e.Tipo, e.JogadorId, e.AssistenteId, e.JogadorSaiuId })
            .ToListAsync(ct);
        foreach (var e in eventos)
        {
            // No gol contra o autor é do adversário.
            if (e.Tipo != TipoEvento.GolContra) ids.Add(e.JogadorId);
            if (e.AssistenteId is int a) ids.Add(a);
            if (e.JogadorSaiuId is int s) ids.Add(s);
        }

        ids.UnionWith(await _db.LigaEscalacoes.AsNoTracking()
            .Where(x => x.TimeId == timeId && x.Partida.Rodada.LigaId == ligaId)
            .Select(x => x.JogadorId).ToListAsync(ct));

        return await _db.Players.AsNoTracking()
            .Where(p => ids.Contains(p.PlayerId))
            .Select(p => new NomesPes.Candidato(p.PlayerId, p.Name, p.PositionId,
                p.TeamRosters.Where(t => t.TeamId == timeId).Select(t => t.NumeroCamisa).FirstOrDefault()))
            .ToListAsync(ct);
    }
}
