namespace Fc25Draft.Core.Entities;

/// <summary>Categoria da academia: define vagas, PD-base, leilão da concessão, manutenção e imposto.</summary>
public enum CategoriaAcademia
{
    Regional = 1,
    Nacional = 2,
    Elite = 3
}

/// <summary>
/// Academia da CBFV (CBFV Academy System). Cada uma é um time da Liga de Base (<see cref="Team.EhBase"/>).
/// Os atletas continuam SEM CLUBE no site: pertencem à CBFV e ficam ligados à academia por <see cref="AcademiaVinculo"/>.
/// O caixa da academia (<see cref="Saldo"/>) é dela, não dos clubes donos; o extrato fica em <see cref="AcademiaMovimento"/>.
/// </summary>
public class Academia
{
    public Guid AcademiaId { get; set; }
    public string Nome { get; set; } = null!;
    public CategoriaAcademia Categoria { get; set; }

    /// <summary>Time da Liga de Base que joga com os atletas desta academia.</summary>
    public Guid TimeBaseId { get; set; }

    /// <summary>Vagas de atleta (complementos não contam).</summary>
    public int Vagas { get; set; }

    /// <summary>PD-base da categoria (pontos de desenvolvimento por atleta e temporada).</summary>
    public int PdBase { get; set; }

    /// <summary>Caixa próprio da academia. Todo movimento grava um <see cref="AcademiaMovimento"/>.</summary>
    public decimal Saldo { get; set; }

    public DateTime CriadaEm { get; set; }

    /// <summary>
    /// Treinador posto pela CBFV para escalar o time da base (pedido de 20/12/2026): manda só na escalação, junto com os
    /// donos. Serve sobretudo para a academia sem dono não ficar largada. Pode ser qualquer treinador ativo, com ou sem clube.
    /// </summary>
    public Guid? TreinadorBaseId { get; set; }

    /// <summary>Auxiliar da base, também posto pela CBFV (pedido de 20/12/2026): o mesmo poder do treinador da base, só a escalação.</summary>
    public Guid? AuxiliarBaseId { get; set; }

    public Team TimeBase { get; set; } = null!;
    public Treinador? TreinadorBase { get; set; }
    public Treinador? AuxiliarBase { get; set; }
    public ICollection<AcademiaVinculo> Vinculos { get; set; } = new List<AcademiaVinculo>();
    public ICollection<AcademiaConcessao> Concessoes { get; set; } = new List<AcademiaConcessao>();
    public ICollection<AcademiaDepartamento> Departamentos { get; set; } = new List<AcademiaDepartamento>();
}

/// <summary>
/// Concessão da academia a um clube (e um parceiro, opcional, que administra junto). Sem prazo: vale até ser revendida
/// ou encerrada pela CBFV (<see cref="TemporadaFim"/> = <c>AcademiasRegras.ConcessaoSemFim</c>).
/// A contribuição de cada um (em %) divide o que os clubes pagam e recebem.
/// </summary>
public class AcademiaConcessao
{
    public Guid ConcessaoId { get; set; }
    public Guid AcademiaId { get; set; }
    public Guid AdministradorId { get; set; }
    public Guid? ParceiroId { get; set; }

    /// <summary>
    /// Parte do administrador (0–100) nos custos e receitas da academia depois do leilão. Sem parceiro é sempre 100;
    /// com parceiro começa em 50 e os donos mudam na Minha Academia (o lance tem a divisão própria, só do pagamento).
    /// </summary>
    public int PercentualAdministrador { get; set; } = 100;

    /// <summary>Divisão nova proposta por um dos donos, esperando o outro aceitar (ele passaria a pagar mais).</summary>
    public int? PercentualProposto { get; set; }
    public Guid? PropostoPorId { get; set; }
    public DateTime? PropostoEm { get; set; }

    public int TemporadaInicio { get; set; }
    public int TemporadaFim { get; set; }

    /// <summary>Lance vencedor (nominal) e quanto foi pago com o desconto da influência.</summary>
    public decimal ValorLance { get; set; }
    public decimal ValorPago { get; set; }
    public decimal DescontoPercentual { get; set; }

    public Guid? LeilaoId { get; set; }
    public DateTime CriadaEm { get; set; }

    /// <summary>Encerrada antes do fim (pelo admin, ex.: inadimplência). Nula = segue até <see cref="TemporadaFim"/>.</summary>
    public DateTime? EncerradaEm { get; set; }
    public string? MotivoEncerramento { get; set; }

    /// <summary>Concessão anterior, quando esta veio de uma revenda autorizada pela CBFV (Art. 65).</summary>
    public Guid? RevendaDeId { get; set; }

    public Academia Academia { get; set; } = null!;
    public Team Administrador { get; set; } = null!;
    public Team? Parceiro { get; set; }
}

public enum StatusLeilaoAcademia
{
    Aberto = 1,
    Encerrado = 2,
    Cancelado = 3
}

/// <summary>Leilão da concessão de uma academia. Lances fechados: cada clube só vê o seu; o admin vê todos.</summary>
public class AcademiaLeilao
{
    public Guid LeilaoId { get; set; }
    public Guid AcademiaId { get; set; }
    public int Temporada { get; set; }
    public StatusLeilaoAcademia Status { get; set; }
    public DateTime AbertoEm { get; set; }

    /// <summary>
    /// Quando o leilão fecha sozinho (UTC). Lance que passa à frente nos últimos 15 minutos empurra 15 minutos.
    /// Nulo = sem relógio (o admin encerra na mão).
    /// </summary>
    public DateTime? FechaEm { get; set; }

    public DateTime? EncerradoEm { get; set; }
    public Guid? ConcessaoId { get; set; }

    /// <summary>Resumo do encerramento ("sem lances", "vencedor…", "lances inválidos pulados…").</summary>
    public string? Resultado { get; set; }

    public Academia Academia { get; set; } = null!;
    public ICollection<AcademiaLance> Lances { get; set; } = new List<AcademiaLance>();
}

/// <summary>Lance de um clube (administrador, com parceiro opcional). Um lance por administrador por leilão; trocar o valor substitui.</summary>
public class AcademiaLance
{
    public Guid LanceId { get; set; }
    public Guid LeilaoId { get; set; }
    public Guid AdministradorId { get; set; }
    public Guid? ParceiroId { get; set; }
    public int PercentualAdministrador { get; set; } = 100;
    public decimal Valor { get; set; }

    /// <summary>
    /// O parceiro aceitou entrar (com este valor e esta divisão). Mudar o lance zera a confirmação.
    /// Lance com parceiro sem confirmação não vale no encerramento.
    /// </summary>
    public DateTime? ParceiroConfirmadoEm { get; set; }

    /// <summary>Influência do administrador (congelada na temporada) no momento do lance: desempate e desconto.</summary>
    public int Influencia { get; set; }

    public DateTime CriadoEm { get; set; }
    public DateTime AtualizadoEm { get; set; }

    public AcademiaLeilao Leilao { get; set; } = null!;
    public Team Administrador { get; set; } = null!;
    public Team? Parceiro { get; set; }
}

/// <summary>
/// Passagem de um jogador por uma academia (entrada/saída), para dividir a compensação pelo tempo de formação.
/// <see cref="Complemento"/>: jogador de 24–25 anos que só completa o elenco da Liga de Base — NÃO é da academia
/// (sem vaga, sem compensação, vendido pelo leilão normal).
/// </summary>
public class AcademiaVinculo
{
    public Guid VinculoId { get; set; }
    public Guid AcademiaId { get; set; }
    public int PlayerId { get; set; }
    public bool Complemento { get; set; }
    public int TemporadaEntrada { get; set; }
    public DateTime EntradaEm { get; set; }
    public DateTime? SaidaEm { get; set; }

    /// <summary>"DRAFT", "LEILAO", "IDADE", "TRANSFERIDO" (outra academia), "ADMIN" (tirado à mão).</summary>
    public string? MotivoSaida { get; set; }

    public Academia Academia { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
}

/// <summary>
/// Sobe e desce (pedido de 18/12/2026): cada sócio desce até 2 jogadores do clube dele para a base e sobe até 1 atleta da
/// academia para o clube. Quem desce continua do clube; quem sobe continua da academia. Volta quando o sócio quiser e,
/// na virada, todos voltam. Só vale enquanto o clube é dono e o jogador continua onde estava (do clube / da academia).
/// </summary>
public class AcademiaCessao
{
    public Guid CessaoId { get; set; }
    public Guid AcademiaId { get; set; }
    public int PlayerId { get; set; }

    /// <summary>Clube do sócio: de onde o jogador desceu, ou para onde o atleta subiu.</summary>
    public Guid TimeId { get; set; }

    public Enums.TipoCessaoAcademia Tipo { get; set; }
    public int Temporada { get; set; }
    public DateTime InicioEm { get; set; }
    public DateTime? FimEm { get; set; }

    /// <summary>"VOLTOU" (o sócio devolveu), "VIRADA", "ADMIN", "SAIU" (deixou o clube/a academia), "DONO" (deixou de ser dono).</summary>
    public string? MotivoFim { get; set; }

    public Academia Academia { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
    public Team Time { get; set; } = null!;
}

/// <summary>
/// Atleta que saiu de academia para um clube (draft ou leilão). Guarda a 1ª transferência entre clubes, que paga 10%
/// às academias de formação; depois dela, nada mais.
/// </summary>
public class AcademiaEgresso
{
    public Guid EgressoId { get; set; }
    public int PlayerId { get; set; }

    /// <summary>"DRAFT" ou "LEILAO".</summary>
    public string Via { get; set; } = null!;
    public Guid TeamId { get; set; }
    public int? Temporada { get; set; }
    public DateTime SaiuEm { get; set; }

    /// <summary>Valor que gerou a receita da saída (valor do site no draft; lance no leilão).</summary>
    public decimal ValorBase { get; set; }

    public DateTime? PrimeiraTransferenciaEm { get; set; }
    public decimal? PrimeiraTransferenciaValor { get; set; }

    public Player Jogador { get; set; } = null!;
    public Team Team { get; set; } = null!;
}

/// <summary>Pontos de Influência de um clube numa temporada (calculados no início e congelados).</summary>
public class AcademiaInfluencia
{
    public Guid Id { get; set; }
    public int Temporada { get; set; }
    public Guid TeamId { get; set; }
    public int Influencia { get; set; }
    public decimal Caixa { get; set; }
    public double IndiceCaixa { get; set; }

    /// <summary>Pontos de Reputação (PR) do clube na temporada anterior (Art. 13–14).</summary>
    public int Reputacao { get; set; }
    public double IndiceReputacao { get; set; }
    public DateTime CalculadaEm { get; set; }

    public Team Team { get; set; } = null!;
}

/// <summary>Extrato do caixa da academia. <see cref="Valor"/> com sinal: positivo entrou, negativo saiu.</summary>
public class AcademiaMovimento
{
    public Guid MovimentoId { get; set; }
    public Guid AcademiaId { get; set; }
    public DateTime DataUtc { get; set; }
    public decimal Valor { get; set; }
    public string Origem { get; set; } = null!;
    public string Descricao { get; set; } = null!;
    public int? Temporada { get; set; }
    public int? PlayerId { get; set; }
    public Guid? TeamId { get; set; }

    public Academia Academia { get; set; } = null!;
}

/// <summary>
/// Cobrança por temporada (manutenção ou imposto): uma por academia/tipo/temporada — é a trava contra cobrar duas vezes.
/// Na manutenção, <see cref="ValorNaoPago"/> &gt; 0 é inadimplência: advertência, bloqueio de departamentos e de renovação
/// até quitar (o administrador paga) ou a CBFV perdoar. Dívida é da concessão que foi cobrada (<see cref="ConcessaoId"/>).
/// </summary>
public class AcademiaCobranca
{
    public Guid CobrancaId { get; set; }
    public Guid AcademiaId { get; set; }
    public int Temporada { get; set; }

    /// <summary>"MANUTENCAO" ou "IMPOSTO".</summary>
    public string Tipo { get; set; } = null!;
    public decimal Valor { get; set; }
    public decimal PagoPelaAcademia { get; set; }
    public decimal PagoPelosClubes { get; set; }
    public decimal ValorNaoPago { get; set; }
    public Guid? ConcessaoId { get; set; }
    public DateTime CobradaEm { get; set; }

    /// <summary>Pago depois, na quitação da dívida (já somado em PagoPelaAcademia/PagoPelosClubes).</summary>
    public decimal ValorQuitado { get; set; }

    /// <summary>Dívida que a CBFV perdoou (não foi paga).</summary>
    public decimal ValorPerdoado { get; set; }
    public DateTime? QuitadaEm { get; set; }
    public string? Observacao { get; set; }

    public Academia Academia { get; set; } = null!;
}

/// <summary>
/// Proteção no draft (pedido do João, 19/12/2026): antes do draft os sócios protegem alguns atletas da academia
/// (Elite 4, Nacional 2, Regional 1), que ficam fora do draft. Vale para UM draft: quando ele termina, a proteção acaba.
/// Na dupla os dois decidem: um sócio propõe a lista (<see cref="ConfirmadaEm"/> nula) e o outro confirma.
/// </summary>
public class AcademiaProtecao
{
    public Guid ProtecaoId { get; set; }
    public Guid AcademiaId { get; set; }
    public int PlayerId { get; set; }
    public Guid PropostaPorId { get; set; }
    public DateTime CriadaEm { get; set; }

    /// <summary>Nula enquanto o outro sócio não confirma (só a confirmada tira o jogador do draft).</summary>
    public DateTime? ConfirmadaEm { get; set; }

    /// <summary>O draft para o qual valia terminou.</summary>
    public DateTime? ConsumidaEm { get; set; }

    public Academia Academia { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
}

/// <summary>
/// Compra facilitada (19/12/2026): no fim da temporada o sócio leva até 2 atletas da própria academia pagando 50% do
/// valor no site. Na dupla o outro sócio aceita e recebe metade do que é pago (a outra metade vai ao caixa da academia).
/// As metas (pelo potencial e pela posição, 20/12/2026) correm na temporada seguinte e são conferidas na virada dela: cumpridas,
/// não paga mais nada; senão (ou se vender o jogador antes), paga os outros 50% como multa.
/// </summary>
public class AcademiaCompraFacilitada
{
    public Guid CompraId { get; set; }
    public Guid AcademiaId { get; set; }
    public int PlayerId { get; set; }

    /// <summary>Clube do sócio que compra.</summary>
    public Guid CompradorId { get; set; }

    /// <summary>O outro sócio da dupla na compra (aceita e recebe metade do que é pago); nulo se a academia é de um só.</summary>
    public Guid? OutroSocioId { get; set; }

    public Enums.StatusCompraFacilitada Status { get; set; }
    public DateTime PedidaEm { get; set; }
    public DateTime? RespondidaEm { get; set; }
    public DateTime? ExecutadaEm { get; set; }

    /// <summary>Valor do jogador no site quando a compra foi feita.</summary>
    public decimal ValorReferencia { get; set; }
    public decimal ValorPago { get; set; }
    public decimal? Multa { get; set; }

    /// <summary>Temporada em que as metas valem (a seguinte à da compra).</summary>
    public int TemporadaMetas { get; set; }

    /// <summary>
    /// Faixa do potencial gravada na compra (define as metas, ver <see cref="Utilities.MetasCompraFacilitada"/>). Nula nas compras
    /// feitas antes das metas novas (20/12/2026): a faixa é gravada na primeira conferência, pelo potencial de então.
    /// </summary>
    public Enums.FaixaPotencial? Faixa { get; set; }

    /// <summary>Posição do jogador na compra (a meta do potencial alto depende dela); nula como <see cref="Faixa"/>.</summary>
    public int? PosicaoId { get; set; }

    public DateTime? ConferidaEm { get; set; }

    /// <summary>Texto do que foi conferido (jogos, titular, nota, treino) ou do motivo da multa.</summary>
    public string? Resultado { get; set; }

    public Academia Academia { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
    public Team Comprador { get; set; } = null!;
}

/// <summary>
/// Compra definitiva por proposta (19/12/2026): um clube que não é sócio oferece pelo menos 80% do valor no site, só
/// com o mercado aberto; os sócios aceitam (na dupla, os dois). Do valor, 50% vai ao caixa da academia e 50% aos sócios.
/// </summary>
public class AcademiaProposta
{
    public Guid PropostaId { get; set; }
    public Guid AcademiaId { get; set; }
    public int PlayerId { get; set; }
    public Guid CompradorId { get; set; }
    public decimal Valor { get; set; }
    public Enums.StatusPropostaAcademia Status { get; set; }
    public DateTime CriadaEm { get; set; }

    /// <summary>Aceite de cada sócio (na dupla a compra só sai com os dois).</summary>
    public DateTime? AceitaPeloAdministradorEm { get; set; }
    public DateTime? AceitaPeloParceiroEm { get; set; }

    public DateTime? FechadaEm { get; set; }
    public Guid? FechadaPorId { get; set; }

    public Academia Academia { get; set; } = null!;
    public Player Jogador { get; set; } = null!;
    public Team Comprador { get; set; } = null!;
}
