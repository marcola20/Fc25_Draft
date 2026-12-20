using System.Globalization;
using System.Text.Json.Nodes;
using Fc25Draft.Core.Enums;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services.Chat;

/// <summary>Quem está perguntando: a pessoa do token e o clube dela agora (nulo para admin sem clube).</summary>
public sealed record QuemPergunta(Guid? TreinadorId, string Nome, string? Papel, Guid? TimeId, string? TimeNome, bool EhAdmin);

/// <summary>
/// As consultas do momento que o Gemini pode pedir. Os números saem do banco, pelas mesmas contas das telas;
/// o Gemini só explica. O caixa é só o do próprio clube de quem pergunta.
/// </summary>
public sealed class ChatConsultas
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    private readonly DraftDbContext _db;
    private readonly IParticipacaoService? _participacao;

    public ChatConsultas(DraftDbContext db, IParticipacaoService? participacao)
    {
        _db = db;
        _participacao = participacao;
    }

    public static IReadOnlyList<GeminiFerramenta> Ferramentas(QuemPergunta quem)
    {
        var vazio = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
        var lista = new List<GeminiFerramenta>
        {
            new("calendario",
                "Próximas datas da temporada da CBFV: rodadas da Série A, Série B, Copa e Liga de base, janelas de transferência, draft, virada.",
                vazio),
            new("valor_do_jogador",
                "Valor de mercado de hoje de um jogador, com o clube dele, a posição e o overall. Use o nome como a pessoa escreveu.",
                new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject { ["nome"] = new JsonObject { ["type"] = "string", ["description"] = "Nome ou parte do nome do jogador" } },
                    ["required"] = new JsonArray("nome")
                }),
            new("tabela",
                "Classificação atual de uma competição em andamento: posição, pontos, jogos, vitórias, empates, derrotas e saldo de cada time.",
                new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["competicao"] = new JsonObject
                        {
                            ["type"] = "string",
                            ["enum"] = new JsonArray("serie_a", "serie_b", "copa", "base"),
                            ["description"] = "Qual competição"
                        }
                    },
                    ["required"] = new JsonArray("competicao")
                })
        };

        if (quem.TimeId is not null)
        {
            lista.Add(new("meu_proximo_jogo",
                $"Próximos jogos marcados do clube de quem pergunta ({quem.TimeNome}): competição, rodada, adversário, mando e data.",
                vazio));
            lista.Add(new("meu_caixa",
                $"Caixa do clube de quem pergunta ({quem.TimeNome}): saldo, quanto está preso em lances e quanto está livre. Só o próprio clube.",
                vazio));
        }
        return lista;
    }

    public async Task<JsonObject> ExecutarAsync(string nome, JsonObject args, QuemPergunta quem, CancellationToken ct) => nome switch
    {
        "calendario" => await CalendarioAsync(ct),
        "meu_proximo_jogo" when quem.TimeId is Guid t => await ProximosJogosAsync(t, ct),
        "meu_caixa" when quem.TimeId is Guid t => await CaixaAsync(t, ct),
        "valor_do_jogador" => await ValorAsync(args["nome"]?.GetValue<string>() ?? "", ct),
        "tabela" => await TabelaAsync(args["competicao"]?.GetValue<string>() ?? "", ct),
        _ => new JsonObject { ["erro"] = "Consulta não disponível para esta pessoa." }
    };

    private async Task<JsonObject> CalendarioAsync(CancellationToken ct)
    {
        var calendario = await new LigaPublicService(_db).GetCalendarioAtualAsync(ct);
        if (calendario is null || calendario.Datas.Count == 0)
            return new JsonObject { ["aviso"] = "O calendário da temporada ainda não foi definido." };

        var hoje = HorarioDeBrasilia.Agora(TimeProvider.System).Date;
        var proximas = calendario.Datas
            .Where(d => d.Quando.Date >= hoje.AddDays(-1) || (d.Abre is DateTime abre && abre.Date >= hoje))
            .OrderBy(d => d.Quando)
            .Take(12)
            .Select(d => (JsonNode)new JsonObject
            {
                ["quando"] = d.Quando.ToString("ddd dd/MM/yyyy HH:mm", Br),
                ["abre"] = d.Abre?.ToString("ddd dd/MM/yyyy HH:mm", Br),
                ["o_que"] = d.Titulo,
                ["detalhe"] = d.Detalhe
            })
            .ToArray();

        return new JsonObject
        {
            ["temporada"] = calendario.Temporada,
            ["hoje"] = hoje.ToString("ddd dd/MM/yyyy", Br),
            ["proximas_datas"] = new JsonArray(proximas)
        };
    }

    private async Task<JsonObject> ProximosJogosAsync(Guid timeId, CancellationToken ct)
    {
        var jogos = await _db.LigaPartidas.AsNoTracking()
            .Where(p => p.Status != PartidaStatus.Encerrada && (p.TimeCasaId == timeId || p.TimeForaId == timeId))
            .Select(p => new
            {
                Quando = p.DataHora ?? p.Rodada.DataHora,
                Competicao = p.Rodada.Liga.Nome,
                p.Rodada.Numero,
                EmCasa = p.TimeCasaId == timeId,
                Adversario = p.TimeCasaId == timeId ? p.TimeFora.TeamName : p.TimeCasa.TeamName,
                p.Status
            })
            .ToListAsync(ct);

        var proximos = jogos
            .OrderBy(j => j.Quando ?? DateTime.MaxValue)
            .Take(3)
            .Select(j => (JsonNode)new JsonObject
            {
                ["quando"] = j.Quando?.ToString("ddd dd/MM/yyyy HH:mm", Br) ?? "data a definir",
                ["competicao"] = j.Competicao,
                ["rodada"] = j.Numero,
                ["mando"] = j.EmCasa ? "em casa" : "fora",
                ["adversario"] = j.Adversario,
                ["em_andamento"] = j.Status == PartidaStatus.EmAndamento
            })
            .ToArray();

        return proximos.Length == 0
            ? new JsonObject { ["aviso"] = "Nenhum jogo marcado para o clube agora." }
            : new JsonObject { ["jogos"] = new JsonArray(proximos) };
    }

    private async Task<JsonObject> CaixaAsync(Guid timeId, CancellationToken ct)
    {
        var time = await _db.Teams.AsNoTracking()
            .Where(t => t.TeamId == timeId)
            .Select(t => new { t.TeamName, t.Budget, t.BudgetBlocked })
            .FirstOrDefaultAsync(ct);
        if (time is null) return new JsonObject { ["erro"] = "Clube não encontrado." };

        return new JsonObject
        {
            ["clube"] = time.TeamName,
            ["saldo"] = Dinheiro(time.Budget),
            ["preso_em_lances"] = Dinheiro(time.BudgetBlocked),
            ["livre"] = Dinheiro(time.Budget - time.BudgetBlocked)
        };
    }

    private async Task<JsonObject> ValorAsync(string nome, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(nome)) return new JsonObject { ["erro"] = "Faltou o nome do jogador." };

        var achados = (await new BuscaService(_db).BuscarAsync(nome, ct)).Jogadores.Take(3).ToList();
        if (achados.Count == 0) return new JsonObject { ["aviso"] = $"Nenhum jogador encontrado com \"{nome}\"." };

        var precos = new PricingService(_db, _participacao);
        var lista = new JsonArray();
        foreach (var j in achados)
        {
            string valor;
            try { valor = Dinheiro((await precos.CalculateForPlayerAsync(j.PlayerId, ct)).BasePrice); }
            catch (Exception) { valor = "sem valor (falta a idade no cadastro)"; }

            lista.Add(new JsonObject
            {
                ["jogador"] = j.Nome,
                ["posicao"] = j.Posicao,
                ["overall"] = j.Overall,
                ["clube"] = j.TimeNome ?? "sem clube",
                ["valor_de_mercado"] = valor,
                ["pagina"] = $"/players/details/{j.PlayerId}"
            });
        }
        return new JsonObject { ["jogadores"] = lista };
    }

    private async Task<JsonObject> TabelaAsync(string competicao, CancellationToken ct)
    {
        var ligas = new LigaPublicService(_db);
        var ativas = await ligas.ListAtivasAsync(ct);
        var liga = competicao switch
        {
            "serie_a" => ativas.FirstOrDefault(l => l.Tipo == TipoCompetition.Liga && l.Divisao == Divisao.SerieA),
            "serie_b" => ativas.FirstOrDefault(l => l.Tipo == TipoCompetition.Liga && l.Divisao == Divisao.SerieB),
            "base" => ativas.FirstOrDefault(l => l.Divisao == Divisao.Base),
            "copa" => ativas.FirstOrDefault(l => l.Tipo == TipoCompetition.Copa),
            _ => null
        };
        if (liga is null) return new JsonObject { ["aviso"] = "Essa competição não está em andamento agora." };

        var tabela = await ligas.GetClassificacaoAsync(liga.LigaId, ct);
        return new JsonObject
        {
            ["competicao"] = liga.Nome,
            ["pagina"] = "/liga/classificacao",
            ["times"] = new JsonArray(tabela.Select(t => (JsonNode)new JsonObject
            {
                ["pos"] = t.Posicao,
                ["time"] = t.TimeNome,
                ["pts"] = t.Pontos,
                ["j"] = t.Jogos,
                ["v"] = t.Vitorias,
                ["e"] = t.Empates,
                ["d"] = t.Derrotas,
                ["sg"] = t.SaldoGols,
                ["grupo"] = t.Grupo?.ToString()
            }).ToArray())
        };
    }

    /// <summary>Como as telas mostram: "R$ 51,3 mi".</summary>
    public static string Dinheiro(decimal valor)
    {
        var sinal = valor < 0 ? "-" : "";
        var abs = Math.Abs(valor);
        return abs switch
        {
            >= 1_000_000_000 => $"{sinal}R$ {(abs / 1_000_000_000).ToString("0.0", Br)} bi",
            >= 1_000_000 => $"{sinal}R$ {(abs / 1_000_000).ToString("0.0", Br)} mi",
            _ => sinal + abs.ToString("C0", Br)
        };
    }
}
