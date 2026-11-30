# Tira os pacotes de jogo, dia de jogo e bolão criados desde um horário (Brasília), abertos ou não.
# Uso depois de zerar jogos enviados por engano (zerar-jogos-importados.ps1).
# Sem -Aplicar só MOSTRA; com -Aplicar tira e grava.
#
#   $env:PROD_DATABASE_URL = "postgresql://..."
#   powershell -ExecutionPolicy Bypass -File .\scripts\tirar-pacotes-desde.ps1 -Desde "2026-11-30 03:50"
#   powershell -ExecutionPolicy Bypass -File .\scripts\tirar-pacotes-desde.ps1 -Desde "2026-11-30 03:50" -Aplicar

param([Parameter(Mandatory = $true)][string]$Desde, [switch]$Aplicar)

$ErrorActionPreference = 'Stop'
$container = 'cbfv-db'

if ([string]::IsNullOrWhiteSpace($env:PROD_DATABASE_URL)) {
    Write-Host 'ERRO: defina $env:PROD_DATABASE_URL neste terminal antes.' -ForegroundColor Red; exit 1
}
if ((docker ps --filter "name=^$container$" --format '{{.Names}}') -ne $container) {
    Write-Host "ERRO: container $container parado. Abra o Docker Desktop." -ForegroundColor Red; exit 1
}
if ($Desde -notmatch '^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$') {
    Write-Host 'ERRO: use -Desde "AAAA-MM-DD HH:MM" (horario de Brasilia).' -ForegroundColor Red; exit 1
}

docker cp "$PSScriptRoot\tirar-pacotes-desde.sql" "${container}:/tmp/pacotes.sql" | Out-Null
$flag = if ($Aplicar) { 1 } else { 0 }
# O espaço da data vira 'T' para não quebrar o argumento no PowerShell 5.1.
$desdeArg = $Desde -replace ' ', 'T'
docker exec $container psql "--dbname=$env:PROD_DATABASE_URL" -v "desde=$desdeArg" -v aplicar=$flag -f /tmp/pacotes.sql
$codigo = $LASTEXITCODE
docker exec $container rm -f /tmp/pacotes.sql | Out-Null
exit $codigo
