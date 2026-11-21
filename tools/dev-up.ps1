param(
    [int]$PostgresPort = 5432
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    throw "未找到 Podman：$podman。请先安装 Podman Desktop。"
}

$machineRunning = (& $podman machine list --format '{{.Running}}' 2>$null) -contains 'true'
if (-not $machineRunning) {
    Write-Host '启动 Podman 机器...'
    & $podman machine start | Out-Null
}

function Test-ContainerExists([string]$Name) {
    (& $podman ps -a --filter "name=^$Name$" --format '{{.Names}}') -contains $Name
}

function Test-ContainerRunning([string]$Name) {
    (& $podman ps --filter "name=^$Name$" --format '{{.Names}}') -contains $Name
}

function Start-Existing([string]$Name) {
    if (-not (Test-ContainerRunning $Name)) {
        Write-Host "启动已有容器 $Name ..."
        & $podman start $Name | Out-Null
    }
}

# 旧命名容器如果还在运行，会占用端口；提示后由负责人决定是否清理。
foreach ($legacy in @('mc609-postgres', 'mc609-mailpit')) {
    if (Test-ContainerRunning $legacy) {
        Write-Warning "旧容器 $legacy 仍在运行，请先停止以免端口冲突。"
    }
}

$networkExists = (& $podman network ls --format '{{.Name}}') -contains 'cardo'
if (-not $networkExists) {
    Write-Host '创建容器网络 cardo ...'
    & $podman network create cardo | Out-Null
}

if (Test-ContainerExists 'cardo-postgres') {
    Start-Existing 'cardo-postgres'
}
else {
    Write-Host '创建 PostgreSQL 容器...'
    & $podman run -d --name cardo-postgres `
        -e POSTGRES_USER=cardo `
        -e POSTGRES_PASSWORD=cardo `
        -e POSTGRES_DB=cardo `
        -p "${PostgresPort}:5432" `
        -v cardo-pgdata:/var/lib/postgresql/data `
        docker.io/library/postgres:17 | Out-Null
}

if (Test-ContainerExists 'cardo-mailpit') {
    Start-Existing 'cardo-mailpit'
}
else {
    Write-Host '创建 Mailpit 容器...'
    & $podman run -d --name cardo-mailpit `
        -p 1025:1025 `
        -p 8025:8025 `
        docker.io/axllent/mailpit:v1.33.1 | Out-Null
}

if (Test-ContainerExists 'cardo-etcd') {
    Start-Existing 'cardo-etcd'
}
else {
    Write-Host '创建 etcd 容器...'
    & $podman run -d --name cardo-etcd --network cardo --network-alias etcd `
        -v cardo-etcd-data:/etcd-data `
        quay.io/coreos/etcd:v3.5.36 `
        etcd `
        --name=cardo-etcd `
        --data-dir=/etcd-data `
        --advertise-client-urls=http://0.0.0.0:2379 `
        --listen-client-urls=http://0.0.0.0:2379 | Out-Null
}

if (Test-ContainerExists 'cardo-apisix') {
    Start-Existing 'cardo-apisix'
}
else {
    Write-Host '创建 APISIX 容器...'
    & $podman create --name cardo-apisix --network cardo `
        -p 9080:9080 `
        -p 9180:9180 `
        docker.io/apache/apisix:3.21.0-debian | Out-Null

    # Windows 下 bind mount 依赖 Podman 机器共享目录，改用 cp 写入配置。
    & $podman cp (Join-Path $repoRoot 'deploy\apisix\config.yaml') 'cardo-apisix:/usr/local/apisix/conf/config.yaml'
    & $podman start cardo-apisix | Out-Null
}

Write-Host '等待 PostgreSQL 就绪...'
$ready = $false
for ($i = 0; $i -lt 90; $i++) {
    & $podman exec cardo-postgres pg_isready -U cardo -d cardo *> $null
    if ($LASTEXITCODE -eq 0) {
        $ready = $true
        break
    }

    Start-Sleep -Seconds 1
}

if (-not $ready) {
    throw 'PostgreSQL 启动超时，请检查 Podman 机器状态。'
}

Write-Host '等待 etcd 就绪...'
$ready = $false
for ($i = 0; $i -lt 60; $i++) {
    & $podman exec cardo-etcd etcdctl endpoint health *> $null
    if ($LASTEXITCODE -eq 0) {
        $ready = $true
        break
    }

    Start-Sleep -Seconds 1
}

if (-not $ready) {
    throw 'etcd 启动超时。'
}

Write-Host '等待 APISIX Admin API 就绪...'
$ready = $false
for ($i = 0; $i -lt 90; $i++) {
    $status = & curl.exe -s -m 2 -o NUL -w '%{http_code}' `
        -H 'X-API-KEY: cardo-dev-admin-key' `
        'http://127.0.0.1:9180/apisix/admin/routes' 2>$null
    if ($LASTEXITCODE -eq 0 -and $status -eq '200') {
        $ready = $true
        break
    }

    Start-Sleep -Seconds 1
}

if (-not $ready) {
    throw 'APISIX Admin API 启动超时，请查看 podman logs cardo-apisix。'
}

Write-Host ''
Write-Host '依赖环境已就绪：'
Write-Host "  PostgreSQL   localhost:${PostgresPort}（库 cardo，用户 cardo / cardo）"
Write-Host '  Mailpit      SMTP localhost:1025，邮件查看 http://127.0.0.1:8025'
Write-Host '  etcd         localhost:2379（仅供 APISIX 使用）'
Write-Host '  APISIX 数据面 http://127.0.0.1:9080'
Write-Host '  APISIX Admin  http://127.0.0.1:9180（X-API-KEY: cardo-dev-admin-key）'
Write-Host ''
Write-Host '启动控制面板：dotnet run --project src/Cardo.Host'
