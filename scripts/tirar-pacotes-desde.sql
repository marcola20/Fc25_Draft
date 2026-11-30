-- Tira os pacotes de jogo, dia de jogo e bolão criados desde :'desde' (horário de Brasília), inclusive os
-- já abertos (as figurinhas que saíram deles também saem). Rodado pelo tirar-pacotes-desde.ps1.
-- Pacote que ainda era devido por outro jogo volta sozinho (fechado) na próxima reconciliação (5 min):
-- a chave fica livre de novo. Pacote do dia, de reciclagem e do admin não são tocados.
\set ON_ERROR_STOP on

BEGIN;

CREATE TEMP TABLE alvo ON COMMIT DROP AS
SELECT p.*
FROM "PacotesGanhos" p
WHERE p."Origem" IN ('jogo', 'diadejogo', 'bolao')
  AND p."CriadoEm" >= (:'desde'::timestamp AT TIME ZONE 'America/Sao_Paulo') AT TIME ZONE 'UTC';

CREATE TEMP TABLE tiradas ON COMMIT DROP AS
SELECT a."TreinadorId", f AS "FigurinhaId", COUNT(*)::int AS n
FROM alvo a, unnest(a."Figurinhas") AS f
WHERE a."AbertoEm" IS NOT NULL
GROUP BY 1, 2;

\echo
\echo '=== Pacotes que saem (por pessoa) ==='
SELECT t."Nome", a."Origem", a."Motivo",
       COUNT(*) FILTER (WHERE a."AbertoEm" IS NULL) AS fechados,
       COUNT(*) FILTER (WHERE a."AbertoEm" IS NOT NULL) AS abertos
FROM alvo a JOIN "Treinadores" t USING ("TreinadorId")
GROUP BY 1, 2, 3 ORDER BY 1, 2, 3;

\echo '=== Totais ==='
SELECT COUNT(*) AS pacotes, COUNT(*) FILTER (WHERE "AbertoEm" IS NOT NULL) AS abertos,
       (SELECT COALESCE(SUM(n), 0) FROM tiradas) AS figurinhas_que_saem
FROM alvo;

\echo '=== Atencao: figurinha que a pessoa ja nao tem inteira (trocou/reciclou) - fica em 0 ==='
SELECT t."Nome", COUNT(*) AS figurinhas
FROM tiradas x JOIN "Treinadores" t USING ("TreinadorId")
LEFT JOIN "FigurinhasDosTreinadores" f ON f."TreinadorId" = x."TreinadorId" AND f."FigurinhaId" = x."FigurinhaId"
WHERE COALESCE(f."Quantidade", 0) < x.n
GROUP BY 1;

\echo '=== Atencao: trocas, reciclagens e selos desde entao (ficam como estao) ==='
SELECT 'troca' AS o_que, COUNT(*) FROM "TrocasFigurinhas"
WHERE "CriadaEm" >= (:'desde'::timestamp AT TIME ZONE 'America/Sao_Paulo') AT TIME ZONE 'UTC'
UNION ALL
SELECT 'reciclagem', COUNT(*) FROM "PacotesGanhos"
WHERE "Origem" = 'reciclagem' AND "CriadoEm" >= (:'desde'::timestamp AT TIME ZONE 'America/Sao_Paulo') AT TIME ZONE 'UTC'
UNION ALL
SELECT 'selo', COUNT(*) FROM "AlbumConquistas"
WHERE "Em" >= (:'desde'::timestamp AT TIME ZONE 'America/Sao_Paulo') AT TIME ZONE 'UTC';

\if :aplicar
  UPDATE "FigurinhasDosTreinadores" f SET "Quantidade" = GREATEST(f."Quantidade" - x.n, 0)
  FROM tiradas x WHERE f."TreinadorId" = x."TreinadorId" AND f."FigurinhaId" = x."FigurinhaId";

  DELETE FROM "FigurinhasDosTreinadores" f
  USING tiradas x
  WHERE f."TreinadorId" = x."TreinadorId" AND f."FigurinhaId" = x."FigurinhaId" AND f."Quantidade" <= 0;

  DELETE FROM "PacotesGanhos" WHERE "PacoteId" IN (SELECT "PacoteId" FROM alvo);

  \echo '=== PACOTES TIRADOS. Os ainda devidos voltam sozinhos em ate 5 min. ==='
  COMMIT;
\else
  \echo '=== So mostrando: nada foi alterado. Rode de novo com -Aplicar para tirar. ==='
  ROLLBACK;
\endif
