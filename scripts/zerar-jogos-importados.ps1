# Volta para "Agendada" os jogos que o PES importou direto (chave "Segurar" desligada por engano).
# Sem -Aplicar só MOSTRA a lista; com -Aplicar zera e grava.
#
# Uso (Docker Desktop aberto, container cbfv-db rodando):
#   $env:PROD_DATABASE_URL = "postgresql://usuario:senha@host:5432/banco"
#   powershell -ExecutionPolicy Bypass -File .\scripts\zerar-jogos-importados.ps1 -Horas 12
#   powershell -ExecutionPolicy Bypass -File .\scripts\zerar-jogos-importados.ps1 -Horas 12 -Aplicar

param([int]$Horas = 12, [switch]$Aplicar)

$ErrorActionPreference = 'Stop'
$container = 'cbfv-db'

if ([string]::IsNullOrWhiteSpace($env:PROD_DATABASE_URL)) {
    Write-Host 'ERRO: defina $env:PROD_DATABASE_URL neste terminal antes.' -ForegroundColor Red; exit 1
}
if ((docker ps --filter "name=^$container$" --format '{{.Names}}') -ne $container) {
    Write-Host "ERRO: container $container parado. Abra o Docker Desktop." -ForegroundColor Red; exit 1
}

docker cp "$PSScriptRoot\zerar-jogos-importados.sql" "${container}:/tmp/zerar.sql" | Out-Null
$flag = if ($Aplicar) { 1 } else { 0 }
docker exec $container psql "--dbname=$env:PROD_DATABASE_URL" -v horas=$Horas -v aplicar=$flag -f /tmp/zerar.sql
$codigo = $LASTEXITCODE
docker exec $container rm -f /tmp/zerar.sql | Out-Null
exit $codigo
