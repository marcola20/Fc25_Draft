using System.Text.Json;
using System.Text.Json.Nodes;
using Fc25Draft.Core.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Fc25Draft.Infra.Services;

/// <summary>
/// Pênaltis perdidos e defendidos no tempo de jogo: o registro do PES não mostra, então o admin anota no resultado
/// pendente. A anotação fica no JSON guardado (campos "penaltis_perdidos" e "penaltis_defendidos" do jogador), entra
/// nos números do jogador ao liberar e na nota da liga; reenvio do mesmo jogo mantém o que foi anotado.
/// </summary>
public partial class ResultadoPesService
{
    private const string CampoPerdidos = "penaltis_perdidos";
    private const string CampoDefendidos = "penaltis_defendidos";

    /// <param name="lado">"casa" ou "fora", como o jogo aparece no site.</param>
    /// <param name="jogador">Nome do jogador como veio do PES (o da lista de jogadores do envio).</param>
    public async Task AnotarPenaltisAsync(Guid pendenteId, string lado, string jogador, int perdidos, int defendidos,
        CancellationToken ct)
    {
        if (lado is not (Casa or Fora))
            throw new ResultadoPesException(ResultadoPesErro.Invalido, "Lado inválido.");
        if (perdidos is < 0 or > 5 || defendidos is < 0 or > 5)
            throw new ResultadoPesException(ResultadoPesErro.Invalido, "Pênaltis: de 0 a 5.");

        var p = await _db.ResultadosPesPendentes.FirstOrDefaultAsync(x => x.Id == pendenteId, ct)
                ?? throw new ResultadoPesException(ResultadoPesErro.NaoEncontrado,
                    "Resultado pendente não encontrado (já foi liberado ou descartado).");

        // A tela mostra os lados do site; no playoff com mando trocado o JSON guardado está ao contrário.
        if (await MandoTrocadoAsync(await JogoDoPendenteAsync(p, ct), Ler(p.Json), ct))
            lado = lado == Casa ? Fora : Casa;

        var raiz = JsonNode.Parse(p.Json)!.AsObject();
        var entrada = (raiz["jogadores"]?[lado] as JsonArray)?
            .OfType<JsonObject>()
            .FirstOrDefault(j => string.Equals(((string?)j["jogador"])?.Trim(), jogador.Trim(), StringComparison.Ordinal))
            ?? throw new ResultadoPesException(ResultadoPesErro.Invalido, $"\"{jogador}\" não está no registro do jogo.");

        Gravar(entrada, CampoPerdidos, perdidos);
        Gravar(entrada, CampoDefendidos, defendidos);
        p.Json = raiz.ToJsonString(OpcoesJson);
        p.AtualizadoEm = _time.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);

        static void Gravar(JsonObject o, string campo, int valor)
        {
            if (valor > 0) o[campo] = valor;
            else o.Remove(campo);
        }
    }

    /// <summary>
    /// Copia para o envio novo os pênaltis anotados no anterior (mesmo lado, mesmo nome do PES) que o novo não traz.
    /// Nulo quando não há nada a copiar. Os dois JSONs precisam estar com os mesmos lados.
    /// </summary>
    internal static string? ManterPenaltisAnotados(string jsonAnterior, string jsonNovo)
    {
        JsonObject? antigo, novo;
        try
        {
            antigo = JsonNode.Parse(jsonAnterior) as JsonObject;
            novo = JsonNode.Parse(jsonNovo) as JsonObject;
        }
        catch (JsonException) { return null; }
        if (antigo?["jogadores"] is not JsonObject jogadoresAntigos || novo?["jogadores"] is not JsonObject jogadoresNovos)
            return null;

        var mudou = false;
        foreach (var lado in new[] { Casa, Fora })
        {
            if (jogadoresAntigos[lado] is not JsonArray antes || jogadoresNovos[lado] is not JsonArray agora) continue;
            foreach (var a in antes.OfType<JsonObject>())
            {
                var nome = ((string?)a["jogador"])?.Trim();
                if (string.IsNullOrEmpty(nome)) continue;
                var n = agora.OfType<JsonObject>().FirstOrDefault(x => ((string?)x["jogador"])?.Trim() == nome);
                if (n is null) continue;
                foreach (var campo in new[] { CampoPerdidos, CampoDefendidos })
                {
                    if (a[campo] is null || n[campo] is not null) continue;
                    n[campo] = a[campo]!.DeepClone();
                    mudou = true;
                }
            }
        }
        return mudou ? novo.ToJsonString(OpcoesJson) : null;
    }

    private static readonly JsonSerializerOptions OpcoesJson = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}
