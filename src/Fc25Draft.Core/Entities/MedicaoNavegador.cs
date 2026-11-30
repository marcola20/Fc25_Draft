namespace Fc25Draft.Core.Entities;

/// <summary>
/// Um número de velocidade medido no navegador de quem usa o site (tela /admin/desempenho).
/// Não guarda quem foi, IP nem navegador: só a página, o tipo de aparelho e a rede.
/// </summary>
public class MedicaoNavegador
{
    public long Id { get; set; }

    public DateTime Quando { get; set; }

    /// <summary>O endereço da página sem números, códigos e query, como "/times/{id}".</summary>
    public string Pagina { get; set; } = null!;

    /// <summary>LCP, FCP, TTFB, CLS, INP, PRONTA (abriu o site até sair o esqueleto) ou TELA (troca de tela até sair o esqueleto).</summary>
    public string Metrica { get; set; } = null!;

    /// <summary>Em ms (o CLS é o número puro).</summary>
    public double Valor { get; set; }

    /// <summary>"celular" ou "computador".</summary>
    public string Aparelho { get; set; } = null!;

    /// <summary>Tipo de rede que o navegador informa (4g, 3g...); só o Chrome/Android conta.</summary>
    public string? Rede { get; set; }
}
