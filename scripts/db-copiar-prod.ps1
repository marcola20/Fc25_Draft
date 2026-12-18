# Copia o banco de produção para o banco local do Docker (cbfv-db).
# O banco local é APAGADO e recriado; produção é só lida (pg_dump).
#
# Uso (na pasta do projeto, com o Docker Desktop aberto):
#   $env:PROD_DATABASE_URL = "postgresql://usuario:senha@host:5432/banco"
#   powershell -ExecutionPolicy Bypass -File .\scripts\db-copiar-prod.ps1
#
# Outro banco local no lugar do CBFV_DEVELOPMENT (ex.: o cbfv_teste, da configuração "teste" do launch.json):
#   powershell -ExecutionPolicy Bypass -File .\scripts\db-copiar-prod.ps1 -Banco cbfv_teste
#
# A URL fica só na variável de ambiente desta sessão do terminal (não é salva em arquivo).
#
# Os comandos evitam aspas dentro de argumentos: o PowerShell 5.1 as remove ao chamar o docker.

param(
    # Banco local que é apagado e recriado com os dados de produção.
    [ValidatePattern('^[A-Za-z0-9_]+$')]
    [string]$Banco = 'CBFV_DEVELOPMENT'
)

$ErrorActionPreference = 'Stop'

$container = 'cbfv-db'
$banco = $Banco
$arquivoDump = '/tmp/prod.sql'

function Falhar([string]$mensagem) {
    docker exec $container rm -f $arquivoDump 2>$null | Out-Null
    Write-Host ''
    Write-Host "ERRO: $mensagem" -ForegroundColor Red
    exit 1
}

if ([string]::IsNullOrWhiteSpace($env:PROD_DATABASE_URL)) {
    Falhar 'A variável PROD_DATABASE_URL está vazia. Rode $env:PROD_DATABASE_URL = "postgresql://..." neste mesmo terminal antes do script.'
}

$rodando = docker ps --filter "name=^$container$" --format '{{.Names}}'
if ($rodando -ne $container) {
    Falhar "Container $container não está rodando. Abra o Docker Desktop e rode 'docker compose up -d'."
}

# 1) Baixa a produção primeiro: se falhar, o banco local continua intacto.
Write-Host 'Baixando dados de produção (pode levar alguns minutos)...'
docker exec $container pg_dump --no-owner --no-acl --file=$arquivoDump "--dbname=$env:PROD_DATABASE_URL"
if ($LASTEXITCODE -ne 0) { Falhar 'Não foi possível baixar o banco de produção (veja a mensagem acima). O banco local não foi alterado.' }

# O Postgres do Render grava uma opção própria nas colunas (pg_attver), que o Postgres comum não conhece:
# "ALTER TABLE ONLY ... ALTER COLUMN ... SET (pg_attver=123);". Essas linhas saem do arquivo antes de restaurar.
docker exec $container sed -i '/^ALTER.TABLE.ONLY.*SET.(pg_attver=[0-9]*);$/d' $arquivoDump
if ($LASTEXITCODE -ne 0) { Falhar 'Falha ao limpar as opções do Render (pg_attver) do arquivo baixado. O banco local não foi alterado.' }
docker exec $container grep -q pg_attver= $arquivoDump
if ($LASTEXITCODE -eq 0) { Falhar 'Sobrou pg_attver no arquivo baixado num formato que o script não conhece. O banco local não foi alterado.' }

# 2) Recria o banco local.
Write-Host "Recriando banco local $banco..."
docker exec $container dropdb -U postgres --if-exists --force $banco
if ($LASTEXITCODE -ne 0) { Falhar 'Falha ao apagar o banco local.' }
docker exec $container createdb -U postgres $banco
if ($LASTEXITCODE -ne 0) { Falhar 'Falha ao criar o banco local.' }

# 3) Restaura o dump.
Write-Host 'Restaurando no banco local...'
docker exec $container psql -q -U postgres -d $banco -v ON_ERROR_STOP=1 --output=/dev/null --file=$arquivoDump
if ($LASTEXITCODE -ne 0) { Falhar 'Falha ao restaurar os dados no banco local (veja a mensagem acima).' }

# 4) Tira os celulares inscritos nas notificações: são os aparelhos de verdade das pessoas da liga, e o site
#    rodando local mandaria notificação para eles. O SQL vai pela entrada do psql por causa das aspas.
Write-Host 'Removendo os aparelhos inscritos nas notificações...'
'DELETE FROM "InscricoesPush";' | docker exec -i $container psql -q -U postgres -d $banco -v ON_ERROR_STOP=1 --output=/dev/null
if ($LASTEXITCODE -ne 0) { Falhar 'Falha ao remover os aparelhos inscritos nas notificações (InscricoesPush). Não rode o site local antes de apagar essas linhas.' }

docker exec $container rm -f $arquivoDump | Out-Null
Write-Host ''
Write-Host 'Pronto! Banco local atualizado com os dados de produção.' -ForegroundColor Green
