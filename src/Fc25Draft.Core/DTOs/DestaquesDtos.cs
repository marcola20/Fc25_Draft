using System;
using System.Collections.Generic;

namespace Fc25Draft.Core.DTOs;

/// <summary>Time na capa (líder dividido, por exemplo).</summary>
public record DestaqueTimeDto(Guid TimeId, string TimeNome);

/// <summary>Líder de uma liga da temporada; Campeao quando ela já foi encerrada (aí o time é o campeão). Times tem
/// mais de um quando a ponta está empatada em tudo (pontos, vitórias, saldo e gols pró): ninguém lidera sozinho.</summary>
public record DestaqueLiderDto(Guid LigaId, string LigaNome, IReadOnlyList<DestaqueTimeDto> Times, int Pontos, int Jogos, bool Campeao = false);

/// <summary>Sequência que está valendo: Jogos sem perder (melhor fase) ou sem vencer (pior), com o retrospecto nela.
/// Resultados traz os jogos da sequência ("V", "E", "D") na ordem em que aconteceram, o mais recente por último.</summary>
public record DestaqueFaseDto(Guid TimeId, string TimeNome, int Jogos, int Vitorias, int Empates, int Derrotas,
    IReadOnlyList<string> Resultados);

/// <summary>Quem lidera uma contagem da temporada (gols, assistências, clean sheets): Total é o número dele.</summary>
public record DestaqueJogadorDto(int JogadorId, string Nome, string TimeNome, int Total);

public record DestaqueNotaDto(int JogadorId, string Nome, string TimeNome, decimal Media, int Jogos);

/// <summary>Resumo do momento para a página inicial. Cada item é nulo/vazio quando não há o que mostrar.</summary>
public record DestaquesDto(
    IReadOnlyList<DestaqueLiderDto> Lideres,
    IReadOnlyList<DestaqueFaseDto> MelhorFase,
    IReadOnlyList<DestaqueFaseDto> PiorFase,
    IReadOnlyList<DestaqueJogadorDto> Artilheiros,
    IReadOnlyList<DestaqueJogadorDto> Garcons,
    DestaqueNotaDto? MelhorNota,
    IReadOnlyList<DestaqueJogadorDto> Paredoes);
