-- JSON do PES que o site guardou de uma partida (o pendente, se ainda não foi liberado; senão o importado).
-- Usado por exportar-json-do-pes.ps1 (variável :partida).
select j."Json"
from (
    select 1 as ordem, "Json" from "ResultadosPesPendentes" where "PartidaId" = :'partida'::uuid
    union all
    select 2 as ordem, "Json" from "LigaPartidaImportacoes" where "PartidaId" = :'partida'::uuid
) j
order by j.ordem
limit 1;
