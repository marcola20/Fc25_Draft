# Chat de dúvidas

Balão no canto do site, só para quem entrou com token. Cada pergunta segue esta ordem:

1. **Memória**: a mesma pergunta, ou uma de sentido muito parecido (semelhança ≥ `Chat:Semelhanca`, 0,9), já tem resposta guardada. Responde na hora, sem gastar IA.
2. **Gemini (plano grátis)**: lê os trechos mais parecidos do regulamento da temporada, do Manual do Técnico e dos anúncios (texto do site + explicação do admin) e responde. Quando dois textos se contradizem, vale o mais novo. Resposta sem dado do momento fica guardada para as próximas.
3. **Fila**: cai aqui a pergunta que não pôde ir para o Gemini (sem chave, limite do plano grátis, fora do ar, teto de 20 perguntas novas por pessoa por dia) e a que os textos não respondem. Enquanto isso, a pessoa vê os trechos mais parecidos. Também entram na fila a resposta que levou 👎 e a resposta cujo texto mudou (anúncio editado, regulamento salvo).

Consultas do momento que o Gemini pode pedir: calendário, meu próximo jogo, valor de jogador, tabela e meu caixa (só o do próprio clube). Resposta com dado do momento não é guardada.

A base (trechos) é conferida a cada 10 minutos e quando o admin clica em "Conferir a base agora" em `/admin/chat`.

## Ligar o Gemini

1. Em https://aistudio.google.com/apikey, crie uma chave (plano grátis, sem cartão).
2. No Render, em Environment do site, crie a variável `Chat__GeminiApiKey` com a chave.
3. Depois do deploy, `/admin/chat` deve mostrar "Gemini ligado". O sentido dos trechos é calculado nos primeiros minutos.

No plano grátis a Google pode usar as perguntas para melhorar os produtos dela. Para evitar, use uma chave paga.

Outras opções (`appsettings` ou variáveis `Chat__...`): `ModeloResposta` (gemini-3.5-flash-lite), `ModeloSentido` (gemini-embedding-001), `PerguntasNovasPorDia` (20), `Semelhanca` (0.9), `TrechosPorPergunta` (8).

## Responder a fila pelo Claude Code

Quando o admin pedir "responde a fila do chat":

1. Pegue a fila com o token de admin (peça ao admin se não houver `$env:CBFV_ADMIN_TOKEN`):

   ```powershell
   $h = @{ Authorization = "Bearer $env:CBFV_ADMIN_TOKEN" }
   Invoke-RestMethod -Headers $h https://<site>/api/admin/chat/fila | ConvertTo-Json -Depth 6
   ```

   Cada item traz a pergunta, o motivo, quem perguntou, a resposta anterior (👎 ou texto mudou) e os trechos mais parecidos.
2. Responda só com o que está nos trechos, no código do site ou no que o admin confirmar. Na dúvida, pergunte ao admin. Mesmo tom do chat: curto, direto, em português.
3. Grave a resposta:

   ```powershell
   $corpo = @{ resposta = "..."; guardar = $true } | ConvertTo-Json
   Invoke-RestMethod -Method Post -Headers $h -ContentType "application/json; charset=utf-8" `
       -Body ([Text.Encoding]::UTF8.GetBytes($corpo)) https://<site>/api/admin/chat/fila/<id>/responder
   ```

   Use `guardar = $false` quando a resposta vale só para quem perguntou (o caso de um clube, um dado do momento). Com `guardar = $true`, a resposta vira memória e responde junto as perguntas iguais da fila.
4. Pergunta sem sentido ou repetida: `POST .../fila/<id>/descartar`.

Quem perguntou vê a resposta no balão, com aviso de "resposta nova".
