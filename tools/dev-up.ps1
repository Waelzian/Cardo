param(
    [int]$Port = 5432
)

$ErrorActionPreference = 'Stop'

$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    throw "未找到 Podman：$podman。请先安装 Podman Desktop。"
}

$machineRunning = (& $podman machine list --format '{{.Running}}' 2>$null) -contains 'true'
if (-not $machineRunning) {
    Write-Host '启动 Podman 机器...'
    & $podman machine start | Out-Null
}

$exists = (& $podman ps -a --filter 'name=^mc609-postgres$' --format '{{.Names}}') -contains 'mc609-postgres'

if ($exists) {
    $running = (& $podman ps --filter 'name=^mc609-postgres$' --format '{{.Names}}') -contains 'mc609-postgres'
    if (-not $running) {
        Write-Host '启动已有的 PostgreSQL 容器...'
        & $podman start mc609-postgres | Out-Null
    }
}
else {
    Write-Host '创建 PostgreSQL 容器...'
    & $podman run -d --name mc609-postgres `
        -e POSTGRES_USER=mc609 `
        -e POSTGRES_PASSWORD=mc609 `
        -e POSTGRES_DB=mc609 `
        -p "${Port}:5432" `
        -v mc609-pgdata:/var/lib/postgresql/data `
        docker.io/library/postgres:17 | Out-Null
}

Write-Host '等待 PostgreSQL 就绪...'
$postgresReady = $false
for ($i = 0; $i -lt 90; $i++) {
    & $podman exec mc609-postgres pg_isready -U mc609 -d mc609 *> $null
    if ($LASTEXITCODE -eq 0) {
        $postgresReady = $true
        break
    }

    Start-Sleep -Seconds 1
}

if (-not $postgresReady) {
    throw 'PostgreSQL 启动超时，请检查 Podman 机器状态。'
}

$mailpitExists = (& $podman ps -a --filter 'name=^mc609-mailpit$' --format '{{.Names}}') -contains 'mc609-mailpit'

if ($mailpitExists) {
    $running = (& $podman ps --filter 'name=^mc609-mailpit$' --format '{{.Names}}') -contains 'mc609-mailpit'
    if (-not $running) {
        Write-Host '启动已有的 Mailpit 容器...'
        & $podman start mc609-mailpit | Out-Null
    }
}
else {
    Write-Host '创建 Mailpit 容器...'
    & $podman run -d --name mc609-mailpit `
        -p 1025:1025 `
        -p 8025:8025 `
        docker.io/axllent/mailpit:v1.33.1 | Out-Null
}

Write-Host "PostgreSQL 已就绪：localhost:$Port（库 mc609，用户 mc609）"
Write-Host 'Mailpit 已就绪：SMTP localhost:1025，邮件查看 http://127.0.0.1:8025'
