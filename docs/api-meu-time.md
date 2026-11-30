# API de dados do time

Para o treinador puxar os dados das partidas do próprio clube e montar análises ou apps.

## Partidas do time

```
GET https://cbfv-app.onrender.com/api/meu-time/partidas
Authorization: Bearer <seu token de treinador>
```

- O token é o mesmo de entrar no site. Ele só abre o clube em que você está agora: não dá para pedir outro time.
- `?temporada=2011`: só as partidas daquela temporada. Sem esse parâmetro, vêm todas.
- Só entram as partidas **encerradas**. Resultado que o admin está segurando não aparece até ser liberado.
- Também aceita o cabeçalho `X-Team-Token: <token>` no lugar do `Authorization`.
- Errar o token 3 vezes bloqueia o seu IP por um tempo (igual ao login do site).
- Pode ser chamada de um app no navegador, de qualquer endereço (CORS liberado só para GET).

### Exemplo (Python)

```python
import requests, pandas as pd

r = requests.get("https://cbfv-app.onrender.com/api/meu-time/partidas",
                 headers={"Authorization": "Bearer SEU_TOKEN"})
dados = r.json()

jogos = pd.json_normalize(dados["partidas"])          # uma linha por partida
jogos[["etapa", "adversario", "placar.pro", "placar.contra",
       "formacao.pro", "estatisticas.posse.pro", "estatisticas.chutes.pro"]]
```

## O que vem em cada partida

Tudo é visto do lado do seu time: **`pro`** = seu time, **`contra`** = o adversário.

| Campo | O que é |
|---|---|
| `competicao`, `tipoCompeticao`, `temporada` | Nome da competição, `Liga` / `Copa` / `Supercopa`, ano |
| `etapa`, `rodada` | "Rodada 3", "Quartas de final", "Final"...; `rodada` é nulo no mata-mata e nos jogos extras |
| `data`, `mandante`, `adversario` | Quando foi, se você jogou em casa, contra quem |
| `placar` | `pro`, `contra` e também `casa`, `fora` |
| `resultado` | `V`, `E` ou `D` (nos pênaltis vale quem venceu); `wo`, `penaltis`, `penaltisVencedor` |
| `formacao` | Formação de cada lado, tirada dos lugares dos titulares; nula nos jogos mais antigos |
| `estatisticas` | Números do PES por chave: `posse`, `chutes`, `chutes_a_gol`, `passes`, `passes_certos`, `defesas`, `desarmes`, `interceptacoes`, `escanteios`, `cruzamentos`, `faltas`, `cobrancas_de_falta`, `impedimentos`, cada um com `pro` e `contra`. Vazio quando a partida não tem os números |
| `titulares`, `banco` | Jogadores de cada lado: `jogadorId`, `nome`, `lugar` (GK, LCB, CDM1, ST...), `posicao` (posição natural), `nota`, `melhorEmCampo` |
| `eventos` | Lances em ordem: `minuto`, `tipo` (`gol`, `gol_contra`, `cartao_amarelo`, `cartao_vermelho`, `substituicao`), `lado`, `jogador`, `assistente`; na substituição, `jogador` entrou e `saiu` saiu |
| `jogadores` | Registro individual do PES de cada jogador (quando o vídeo tem): minutos, gols, assistências, chutes, passes, desarmes, interceptações, toques, distância de drible, defesas do goleiro... Número nulo = ilegível no vídeo |
