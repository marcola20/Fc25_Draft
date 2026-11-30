-- Volta para "Agendada" os jogos que o PES importou nas últimas :horas horas (enviados sem segurar).
-- Rodado pelo zerar-jogos-importados.ps1. Sem :aplicar = 1 só mostra; com :aplicar = 1 zera e faz COMMIT.
\set ON_ERROR_STOP on

BEGIN;

CREATE TEMP TABLE alvo ON COMMIT DROP AS
SELECT p."PartidaId", r."LigaId", r."RodadaId", r."Numero", r."Desempate", l."Nome" AS liga,
       tc."TeamName" AS casa, p."GolsCasa", p."GolsFora", tf."TeamName" AS fora, p."Status",
       i."AtualizadoEm" AT TIME ZONE 'UTC' AT TIME ZONE 'America/Sao_Paulo' AS importado
FROM "LigaPartidaImportacoes" i
JOIN "LigaPartidas" p ON p."PartidaId" = i."PartidaId"
JOIN "LigaRodadas" r ON r."RodadaId" = p."RodadaId"
JOIN "Ligas" l ON l."LigaId" = r."LigaId"
JOIN "Teams" tc ON tc."TeamId" = p."TimeCasaId"
JOIN "Teams" tf ON tf."TeamId" = p."TimeForaId"
WHERE i."AtualizadoEm" > (now() AT TIME ZONE 'UTC') - make_interval(hours => :horas)
  AND p."Status" <> 0;

\echo
\echo '=== Jogos importados nas ultimas horas (serao zerados) ==='
SELECT liga, "Numero" AS rodada, casa || ' ' || "GolsCasa" || ' x ' || "GolsFora" || ' ' || fora AS jogo,
       to_char(importado, 'DD/MM HH24:MI') AS importado
FROM alvo ORDER BY liga, rodada, casa;

\echo '=== Ja pago automaticamente (fica como esta; reenviar o mesmo resultado nao paga de novo) ==='
SELECT 'Bolao da rodada' AS o_que, b."Motivo" AS detalhe, b."Valor"
FROM "BolaoPremios" b WHERE b."RodadaId" IN (SELECT "RodadaId" FROM alvo)
UNION ALL
SELECT 'Classico', t."TeamName", c."Valor"
FROM "ClassicoPremios" c LEFT JOIN "Teams" t ON t."TeamId" = c."TimeId"
WHERE c."PartidaId" IN (SELECT "PartidaId" FROM alvo);

-- Mata-mata e jogo decisivo mexem no chaveamento: este script não cobre.
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM alvo WHERE "Numero" <= 0 OR "Desempate") THEN
    RAISE EXCEPTION 'Tem jogo de mata-mata/decisivo na lista: o script so zera rodada de pontos corridos.';
  END IF;
END $$;

\if :aplicar
  DELETE FROM "LigaEventos"               WHERE "PartidaId" IN (SELECT "PartidaId" FROM alvo);
  DELETE FROM "LigaNotasJogadores"        WHERE "PartidaId" IN (SELECT "PartidaId" FROM alvo);
  DELETE FROM "LigaEstatisticasJogadores" WHERE "PartidaId" IN (SELECT "PartidaId" FROM alvo);
  DELETE FROM "LigaEscalacoesPartida"     WHERE "PartidaId" IN (SELECT "PartidaId" FROM alvo);
  DELETE FROM "LigaGoleirosPartida"       WHERE "PartidaId" IN (SELECT "PartidaId" FROM alvo);
  DELETE FROM "LigaPartidaImportacoes"    WHERE "PartidaId" IN (SELECT "PartidaId" FROM alvo);

  UPDATE "LigaPartidas" SET "Status" = 0, "GolsCasa" = 0, "GolsFora" = 0, "IniciadaEm" = NULL,
         "EncerradaEm" = NULL, "TemPenaltis" = false, "PenaltisVencedorId" = NULL
  WHERE "PartidaId" IN (SELECT "PartidaId" FROM alvo);

  -- Mesma conta do RecalcularClassificacaoAsync, com os jogos que sobraram.
  WITH jogos AS (
    SELECT r."LigaId", p."PartidaId", p."TimeCasaId" AS time, p."GolsCasa" AS gp, p."GolsFora" AS gc
    FROM "LigaPartidas" p JOIN "LigaRodadas" r ON r."RodadaId" = p."RodadaId"
    WHERE r."LigaId" IN (SELECT "LigaId" FROM alvo) AND r."Numero" > 0 AND NOT r."Desempate" AND p."Status" <> 0
    UNION ALL
    SELECT r."LigaId", p."PartidaId", p."TimeForaId", p."GolsFora", p."GolsCasa"
    FROM "LigaPartidas" p JOIN "LigaRodadas" r ON r."RodadaId" = p."RodadaId"
    WHERE r."LigaId" IN (SELECT "LigaId" FROM alvo) AND r."Numero" > 0 AND NOT r."Desempate" AND p."Status" <> 0
  ), s AS (
    SELECT j."LigaId", j.time,
           SUM(CASE WHEN gp > gc THEN 3 WHEN gp = gc THEN 1 ELSE 0 END) AS pts, COUNT(*) AS jg,
           SUM((gp > gc)::int) AS v, SUM((gp = gc)::int) AS e, SUM((gp < gc)::int) AS d,
           SUM(gp) AS gp, SUM(gc) AS gc,
           SUM((SELECT COUNT(*) FROM "LigaEventos" ev WHERE ev."PartidaId" = j."PartidaId" AND ev."TimeId" = j.time AND ev."Tipo" = 2)) AS ca,
           SUM((SELECT COUNT(*) FROM "LigaEventos" ev WHERE ev."PartidaId" = j."PartidaId" AND ev."TimeId" = j.time AND ev."Tipo" = 3)) AS cv
    FROM jogos j GROUP BY j."LigaId", j.time
  )
  UPDATE "LigaClassificacoes" c SET
    "Pontos" = COALESCE(s.pts - COALESCE((SELECT SUM(pu."PontosSubtraidos") FROM "LigaPunicoes" pu
                                          WHERE pu."LigaId" = c."LigaId" AND pu."TimeId" = c."TimeId"), 0), 0),
    "Jogos" = COALESCE(s.jg, 0), "Vitorias" = COALESCE(s.v, 0), "Empates" = COALESCE(s.e, 0),
    "Derrotas" = COALESCE(s.d, 0), "GolsPro" = COALESCE(s.gp, 0), "GolsContra" = COALESCE(s.gc, 0),
    "CartoesAmarelos" = COALESCE(s.ca, 0), "CartoesVermelhos" = COALESCE(s.cv, 0)
  FROM "LigaClassificacoes" c2 LEFT JOIN s ON s."LigaId" = c2."LigaId" AND s.time = c2."TimeId"
  WHERE c2."ClassificacaoId" = c."ClassificacaoId" AND c."LigaId" IN (SELECT "LigaId" FROM alvo);

  \echo '=== ZERADOS. Pode reenviar com a chave LIGADA. ==='
  COMMIT;
\else
  \echo '=== So mostrando: nada foi alterado. Rode de novo com -Aplicar para zerar. ==='
  ROLLBACK;
\endif
