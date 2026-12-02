# Baixa da produção o JSON do PES que o site guardou de uma partida (para refazer um .json que sumiu da pasta
# de vídeos, por exemplo para reler o registro dos jogadores e reenviar). Não muda nada no banco.
#
# Uso (Docker Desktop aberto, container cbfv-db rodando):
#   $env:PROD_DATABASE_URL = "postgresql://usuario:senha@host:5432/banco"
#   powershell -ExecutionPolicy Bypass -File .\scripts\exportar-json-do-pes.ps1 -Partida <id> -Saida "C:\...\Casa vs Fora.json"
# O id da partida está no resultados_enviados.json do Auto_PES21 ("partida").

param([Parameter(Mandatory)][guid]$Partida, [Parameter(Mandatory)][string]$Saida)

$ErrorActionPreference = 'Stop'
$container = 'cbfv-db'

if ([string]::IsNullOrWhiteSpace($env:PROD_DATABASE_URL)) {
    Write-Host 'ERRO: defina $env:PROD_DATABASE_URL neste terminal antes.' -ForegroundColor Red; exit 1
}
if ((docker ps --filter "name=^$container$" --format '{{.Names}}') -ne $container) {
    Write-Host "ERRO: container $container parado. Abra o Docker Desktop." -ForegroundColor Red; exit 1
}

docker cp "$PSScriptRoot\exportar-json-do-pes.sql" "${container}:/tmp/exportar.sql" | Out-Null
docker exec $container psql "--dbname=$env:PROD_DATABASE_URL" -t -A -v "partida=$Partida" -o /tmp/exportar.json -f /tmp/exportar.sql
$codigo = $LASTEXITCODE
if ($codigo -eq 0) {
    docker cp "${container}:/tmp/exportar.json" "$Saida" | Out-Null
    if ((Get-Item -LiteralPath $Saida).Length -lt 10) {
        Write-Host "ERRO: a partida $Partida nao tem JSON do PES guardado no site." -ForegroundColor Red
        Remove-Item -LiteralPath $Saida
        $codigo = 1
    } else {
        Write-Host "OK: $Saida"
    }
}
docker exec $container rm -f /tmp/exportar.sql /tmp/exportar.json | Out-Null
exit $codigo
