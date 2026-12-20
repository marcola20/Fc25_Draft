using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fc25Draft.Infra.Services.Chat;

/// <summary>Trecho já carregado, para a busca de cada pergunta não ir ao banco.</summary>
public sealed record TrechoEmMemoria(Guid Id, string Fonte, string Titulo, string Link, DateTime Data, string Texto, string Hash, float[]? Vetor);

/// <summary>
/// A base do chat: o regulamento da temporada, o Manual do Técnico e os anúncios (versão do site e a
/// explicação do admin), cortados em trechos. Muda um texto, o trecho velho sai, o novo entra, e as
/// respostas guardadas que usavam o velho ficam "velhas" e vão para a fila.
/// </summary>
public sealed class ChatBaseService : IChatBaseService
{
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static IReadOnlyList<TrechoEmMemoria>? _emMemoria;
    private static string? _ultimaAssinatura;

    /// <summary>Quando a base foi conferida pela última vez (para a tela do admin).</summary>
    public static DateTime? AtualizadaEmUtc { get; private set; }

    private readonly DraftDbContext _db;
    private readonly GeminiCliente _gemini;
    private readonly IChatTextosDoSite? _extras;
    private readonly ILogger<ChatBaseService> _logger;

    public ChatBaseService(DraftDbContext db, GeminiCliente gemini, ILogger<ChatBaseService> logger, IChatTextosDoSite? extras = null)
    {
        _db = db;
        _gemini = gemini;
        _logger = logger;
        _extras = extras;
    }

    /// <summary>Os trechos de agora; carrega do banco na primeira vez.</summary>
    public async Task<IReadOnlyList<TrechoEmMemoria>> TrechosAsync(CancellationToken ct)
    {
        if (_emMemoria is { } prontos) return prontos;
        var lista = await _db.ChatTrechos.AsNoTracking()
            .OrderBy(t => t.Fonte).ThenBy(t => t.Ordem)
            .Select(t => new TrechoEmMemoria(t.ChatTrechoId, t.Fonte, t.Titulo, t.Link, t.Data, t.Texto, t.Hash, t.Vetor))
            .ToListAsync(ct);
        _emMemoria = lista;
        return lista;
    }

    public async Task<(int Novos, int Removidos, int RespostasVelhas)> AtualizarAsync(bool forcar, CancellationToken ct)
    {
        await Trava.WaitAsync(ct);
        try
        {
            var textos = await TextosAsync(ct);
            var desejados = textos
                .SelectMany(t => ChatTextos.Partir(t.Texto).Select((pedaco, i) => new
                {
                    t.Fonte, t.Titulo, t.Link, t.Data, Ordem = i, Texto = pedaco,
                    // Sem a data: salvar o regulamento sem mudar uma seção não envelhece as respostas dela.
                    Hash = ChatTextos.Hash($"{t.Fonte}|{t.Titulo}|{pedaco}")
                }))
                .GroupBy(d => d.Hash).Select(g => g.First())
                .ToList();

            var assinatura = ChatTextos.Hash(string.Join(',', desejados.Select(d => d.Hash)));
            var faltaSentido = _gemini.TemChave && await _db.ChatTrechos.AnyAsync(t => t.Vetor == null, ct);
            AtualizadaEmUtc = DateTime.UtcNow;
            if (!forcar && assinatura == _ultimaAssinatura && !faltaSentido)
                return (0, 0, 0);

            var existentes = await _db.ChatTrechos.ToListAsync(ct);
            var hashesDesejados = desejados.Select(d => d.Hash).ToHashSet();
            var hashesExistentes = existentes.Select(e => e.Hash).ToHashSet();

            var sair = existentes.Where(e => !hashesDesejados.Contains(e.Hash)).ToList();
            _db.ChatTrechos.RemoveRange(sair);

            var agora = DateTime.UtcNow;
            var novos = desejados.Where(d => !hashesExistentes.Contains(d.Hash))
                .Select(d => new ChatTrecho
                {
                    ChatTrechoId = Guid.NewGuid(),
                    Fonte = d.Fonte, Titulo = d.Titulo, Link = d.Link, Data = d.Data,
                    Ordem = d.Ordem, Texto = d.Texto, Hash = d.Hash, CriadoEm = agora
                })
                .ToList();
            _db.ChatTrechos.AddRange(novos);

            // Ordem nova dos que ficaram (um parágrafo entrou antes deles).
            var porHash = desejados.ToDictionary(d => d.Hash);
            foreach (var e in existentes.Where(e => hashesDesejados.Contains(e.Hash)))
            {
                e.Ordem = porHash[e.Hash].Ordem;
                e.Data = porHash[e.Hash].Data;
            }

            var velhas = sair.Count > 0 ? await EnvelhecerRespostasAsync(sair.Select(s => s.Hash).ToHashSet(), agora, ct) : 0;

            await _db.SaveChangesAsync(ct);
            _ultimaAssinatura = assinatura;
            _emMemoria = null;

            if (novos.Count > 0 || sair.Count > 0)
                _logger.LogInformation("Chat: base com {Novos} trechos novos, {Removidos} removidos, {Velhas} respostas para a fila",
                    novos.Count, sair.Count, velhas);

            await CalcularSentidosAsync(ct);
            return (novos.Count, sair.Count, velhas);
        }
        finally
        {
            Trava.Release();
        }
    }

    /// <summary>Respostas guardadas que usavam um trecho que saiu: param de ser usadas e vão para a fila.</summary>
    private async Task<int> EnvelhecerRespostasAsync(HashSet<string> hashesQueSairam, DateTime agora, CancellationToken ct)
    {
        var ativas = await _db.ChatRespostas
            .Where(r => r.Situacao == ChatRespostaSituacao.Ativa && r.TrechosUsados != "")
            .ToListAsync(ct);

        var velhas = 0;
        foreach (var r in ativas)
        {
            var usados = r.TrechosUsados.Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (!usados.Any(hashesQueSairam.Contains)) continue;

            r.Situacao = ChatRespostaSituacao.Velha;
            r.AtualizadoEm = agora;
            velhas++;

            // Uma vez só na fila por resposta.
            var jaNaFila = await _db.ChatPerguntas.AnyAsync(p =>
                p.ChatRespostaId == r.ChatRespostaId && p.Situacao == ChatPerguntaSituacao.NaFila, ct);
            if (jaNaFila) continue;

            _db.ChatPerguntas.Add(new ChatPergunta
            {
                ChatPerguntaId = Guid.NewGuid(),
                Texto = r.Pergunta,
                Resposta = r.Resposta,
                Fontes = r.Fontes,
                ChatRespostaId = r.ChatRespostaId,
                Situacao = ChatPerguntaSituacao.NaFila,
                Motivo = ChatMotivoDaFila.TextoMudou,
                CriadoEm = agora,
                // Ninguém perguntou agora: não acende aviso no balão de ninguém.
                VistaEm = agora
            });
        }
        return velhas;
    }

    /// <summary>Sentido dos trechos que ainda não têm, de 20 em 20. Limite ou queda: para e tenta na próxima volta.</summary>
    private async Task CalcularSentidosAsync(CancellationToken ct)
    {
        if (!_gemini.TemChave) return;

        while (!ct.IsCancellationRequested)
        {
            var lote = await _db.ChatTrechos.Where(t => t.Vetor == null).OrderBy(t => t.CriadoEm).Take(20).ToListAsync(ct);
            if (lote.Count == 0) break;

            try
            {
                var vetores = await _gemini.SentidosAsync(lote.Select(t => $"{t.Titulo}\n{t.Texto}").ToList(), "RETRIEVAL_DOCUMENT", ct);
                for (var i = 0; i < lote.Count; i++) lote[i].Vetor = vetores[i];
                await _db.SaveChangesAsync(ct);
                _emMemoria = null;
            }
            catch (GeminiException ex)
            {
                _logger.LogInformation("Chat: sentido dos trechos fica para depois ({Falha})", ex.Falha);
                break;
            }

            // O plano grátis conta cada texto do lote como um pedido: 40 por minuto deixa folga para as perguntas.
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
        }
    }

    private async Task<IReadOnlyList<ChatTextoDoSite>> TextosAsync(CancellationToken ct)
    {
        var textos = new List<ChatTextoDoSite>();

        var regulamento = await _db.Regulamentos.AsNoTracking().OrderByDescending(r => r.Temporada).FirstOrDefaultAsync(ct);
        if (regulamento is not null)
        {
            textos.Add(new ChatTextoDoSite($"regulamento:{regulamento.Temporada}",
                $"Regulamento {regulamento.Temporada}", "/regulamento", regulamento.AtualizadoEm,
                ChatTextos.HtmlParaTexto(regulamento.Conteudo)));
        }

        // Anúncios que já chegaram às pessoas (no site ou no grupo). Rascunho não entra.
        var anuncios = await _db.Anuncios.AsNoTracking()
            .Where(a => a.PublicadoEm != null || a.EnviadoEm != null)
            .ToListAsync(ct);
        foreach (var a in anuncios)
        {
            var data = a.PublicadoEm ?? a.EnviadoEm ?? a.AtualizadoEm;
            var link = a.PublicadoEm is not null ? $"/anuncios/{a.AnuncioId}" : "/anuncios";
            var titulo = $"Anúncio: {a.Titulo}";
            var doSite = string.IsNullOrWhiteSpace(a.TextoSite) ? a.Texto : a.TextoSite;
            if (!string.IsNullOrWhiteSpace(doSite))
                textos.Add(new ChatTextoDoSite($"anuncio:{a.AnuncioId}:site", titulo, link, data, doSite));
            if (!string.IsNullOrWhiteSpace(a.Explicacao))
                textos.Add(new ChatTextoDoSite($"anuncio:{a.AnuncioId}:explicacao", titulo + " (regra completa)", link, data, a.Explicacao));
        }

        if (_extras is not null)
        {
            try { textos.AddRange(await _extras.ListarAsync(ct)); }
            catch (Exception ex) { _logger.LogWarning(ex, "Chat: não deu para ler os textos fixos do site"); }
        }

        return textos;
    }
}
