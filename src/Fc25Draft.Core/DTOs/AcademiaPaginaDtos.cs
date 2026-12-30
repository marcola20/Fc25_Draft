using Fc25Draft.Core.Entities;

namespace Fc25Draft.Core.DTOs;

/// <summary>
/// Página pública de uma academia (/academias/{id}), que qualquer um abre. Não leva caixa, departamentos, PD, potencial nem
/// propostas de outros clubes: isso é da Minha Academia.
/// </summary>
/// <param name="TenhoClube">O token de quem vê é de um clube (sem clube não dá para fazer proposta).</param>
/// <param name="ValorDoElenco">Soma do valor no site de quem é da academia (sem quem só desceu de um clube).</param>
/// <param name="Formacao">Formação do time no jogo, na Liga de Base mais recente.</param>
public sealed record AcademiaPaginaDto(
    Guid AcademiaId,
    string Nome,
    CategoriaAcademia Categoria,
    Guid TimeBaseId,
    string TimeBase,
    int Vagas,
    int Atletas,
    int Complementos,
    IReadOnlyList<AcademiaPaginaDonoDto> Donos,
    int? DonosDesde,
    string? TreinadorBase,
    string? AuxiliarBase,
    bool LeilaoAberto,
    bool MercadoAberto,
    bool TenhoClube,
    bool SouDono,
    decimal ValorDoElenco,
    Guid? LigaBaseId,
    string? LigaBase,
    string? Formacao,
    MinhaAcademiaTabelaDto? Tabela,
    IReadOnlyList<AcademiaPaginaJogadorDto> Elenco,
    IReadOnlyList<AcademiaAtletaDto> Saidas);

/// <summary>Clube dono da academia e o técnico dele.</summary>
public sealed record AcademiaPaginaDonoDto(Guid TimeId, string Time, string? Tecnico);

/// <summary>Proposta pendente do clube de quem vê.</summary>
public sealed record AcademiaPaginaPropostaDto(Guid PropostaId, decimal Valor);

/// <param name="SubiuPara">Clube de um sócio pelo qual o atleta está jogando agora (não joga pela base).</param>
/// <param name="DesceuDe">Clube de um sócio que emprestou o jogador à base (não é da academia).</param>
/// <param name="AceitaProposta">Atleta da academia (não complemento) com o mercado aberto.</param>
public sealed record AcademiaPaginaJogadorDto(
    int PlayerId,
    string Nome,
    string Posicao,
    int PositionId,
    int? Idade,
    int Overall,
    bool Complemento,
    string? SubiuPara,
    string? DesceuDe,
    decimal Valor,
    decimal PropostaMinima,
    bool AceitaProposta,
    AcademiaPaginaPropostaDto? MinhaProposta,
    MinhaAcademiaNumerosDto Numeros);
