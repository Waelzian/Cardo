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

# APISIX 用固定 IP：HAProxy 只在启动时解析容器名，重启后 IP 变化会导致后端永久 DOWN。
function Get-CardoAddress([int]$Suffix) {
    $subnet = (& $podman network inspect cardo --format '{{range .Subnets}}{{.Subnet}}{{end}}').Trim()
    $network = $subnet.Split('/')[0]
    $base = $network.Substring(0, $network.LastIndexOf('.'))
    return "$base.$Suffix"
}

function Ensure-Apisix {
    param(
        [string]$Name,
        [int]$HttpPort,
        [int]$AdminHostPort,
        [int]$SslPort,
        [int]$StreamPort,
        [string]$Ip,
        [string]$ConfigFile)

    if (Test-ContainerExists $Name) {
        $current = (& $podman inspect $Name --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}').Trim()
        $published = (& $podman inspect $Name --format '{{json .HostConfig.PortBindings}}').Trim()
        if ($current -ne $Ip -or $published -notmatch "${SslPort}|${StreamPort}") {
            # APISIX 本身无状态，路由/上游都在 etcd，重建只换容器。
            Write-Host "重建 $Name 以固定 IP 与 M2.5 端口 ..."
            & $podman rm -f $Name | Out-Null
        }
    }

    if (-not (Test-ContainerExists $Name)) {
        Write-Host "创建 $Name ..."
        & $podman create --name $Name --network cardo --ip $Ip `
            -p "${HttpPort}:${HttpPort}" `
            -p "${AdminHostPort}:9180" `
            -p "${SslPort}:${SslPort}" `
            -p "${StreamPort}:${StreamPort}" `
            docker.io/apache/apisix:3.21.0-debian | Out-Null
    }

    # Windows 下 bind mount 依赖 Podman 机器共享目录，统一用 cp 写入并重启，确保 viewer key 生效。
    & $podman cp $ConfigFile "${Name}:/usr/local/apisix/conf/config.yaml"
    & $podman restart $Name | Out-Null
}

Ensure-Apisix -Name 'cardo-apisix' -HttpPort 9080 -AdminHostPort 9180 `
    -SslPort 9443 -StreamPort 9100 `
    -Ip (Get-CardoAddress 200) -ConfigFile (Join-Path $repoRoot 'deploy\apisix\config.yaml')

# ---- M2: 第二套网关部署、双上游、HAProxy、故障注入代理 ----

if (Test-ContainerExists 'cardo-etcd-b') {
    Start-Existing 'cardo-etcd-b'
}
else {
    Write-Host '创建 etcd-b 容器...'
    & $podman run -d --name cardo-etcd-b --network cardo --network-alias etcd-b `
        -v cardo-etcd-b-data:/etcd-data `
        quay.io/coreos/etcd:v3.5.36 `
        etcd `
        --name=cardo-etcd-b `
        --data-dir=/etcd-data `
        --advertise-client-urls=http://0.0.0.0:2379 `
        --listen-client-urls=http://0.0.0.0:2379 | Out-Null
}

Ensure-Apisix -Name 'cardo-apisix-b' -HttpPort 9081 -AdminHostPort 9181 `
    -SslPort 9444 -StreamPort 9101 `
    -Ip (Get-CardoAddress 201) -ConfigFile (Join-Path $repoRoot 'deploy\apisix\config-b.yaml')

function Ensure-Image([string]$Tag, [string]$Context) {
    # podman images 会输出 localhost/<name>:<tag>，用 image exists 判断更可靠。
    & $podman image exists $Tag *> $null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "构建镜像 $Tag ..."
        & $podman build -t $Tag $Context
        if ($LASTEXITCODE -ne 0) {
            throw "镜像构建失败：$Tag"
        }
    }
}

Ensure-Image 'cardo-upstream-echo:local' (Join-Path $repoRoot 'samples\upstream-echo')
Ensure-Image 'cardo-fault-proxy:local' (Join-Path $repoRoot 'samples\apisix-fault-proxy')

foreach ($echo in @(@{ Name = 'cardo-upstream-a'; Alias = 'upstream-a'; Instance = 'upstream-a' },
                    @{ Name = 'cardo-upstream-b'; Alias = 'upstream-b'; Instance = 'upstream-b' })) {
    if (Test-ContainerExists $echo.Name) {
        Start-Existing $echo.Name
    }
    else {
        Write-Host "创建 $($echo.Name) 容器..."
        & $podman run -d --name $echo.Name --network cardo --network-alias $echo.Alias `
            -e "Echo__Instance=$($echo.Instance)" `
            -e 'Echo__ListenAddress=0.0.0.0' `
            -e 'Echo__ListenPort=8080' `
            -e 'ASPNETCORE_URLS=http://0.0.0.0:8080' `
            cardo-upstream-echo:local | Out-Null
    }
}

if (Test-ContainerExists 'cardo-tcp-echo') {
    Start-Existing 'cardo-tcp-echo'
}
else {
    Write-Host '创建 TCP echo 容器（L4 验收）...'
    & $podman run -d --name cardo-tcp-echo --network cardo --network-alias tcp-echo `
        docker.io/library/alpine:3.21 sh -c 'while true; do nc -l -p 9000 -e /bin/cat; done' | Out-Null
}

# ---- M2.5 ACME：Pebble + challtestsrv + DNS mock ----
if (Test-ContainerExists 'cardo-challtestsrv') {
    Start-Existing 'cardo-challtestsrv'
}
else {
    Write-Host '创建 challtestsrv 容器...'
    & $podman run -d --name cardo-challtestsrv --network cardo --network-alias challtestsrv `
        -p 8053:8053/udp `
        -p 8055:8055 `
        ghcr.io/letsencrypt/pebble-challtestsrv:latest `
        -dns01 :8053 -management :8055 | Out-Null
}

if (-not (Test-ContainerExists 'cardo-pebble')) {
    Write-Host '创建 Pebble 容器...'
    & $podman create --name cardo-pebble --network cardo --network-alias pebble `
        -p 14000:14000 `
        -p 15000:15000 `
        ghcr.io/letsencrypt/pebble:latest `
        -config /test/config/pebble-config.json -dnsserver challtestsrv:8053 -strict | Out-Null
}

& $podman cp (Join-Path $repoRoot 'deploy\pebble\config.json') 'cardo-pebble:/test/config/pebble-config.json'
Start-Existing 'cardo-pebble'

Ensure-Image 'cardo-dns-mock:local' (Join-Path $repoRoot 'samples\dns-provider-mock')

if (Test-ContainerExists 'cardo-dns-mock') {
    Start-Existing 'cardo-dns-mock'
}
else {
    Write-Host '创建 DNS mock 容器...'
    & $podman run -d --name cardo-dns-mock --network cardo --network-alias dns-mock `
        -p 8080:8080 `
        -e 'ASPNETCORE_URLS=http://0.0.0.0:8080' `
        -e 'DNS_MOCK_ZONES=example.test' `
        -e 'DNS_MOCK_CHALLTESTSRV=http://challtestsrv:8055' `
        cardo-dns-mock:local | Out-Null
}

if (Test-ContainerExists 'cardo-haproxy') {
    # 启动推迟到 APISIX 就绪之后：否则健康检查会在 APISIX 重启期间把后端判死。
    Write-Host 'HAProxy 容器已就绪，稍后启动。'
}
else {
    Write-Host '创建 HAProxy 容器...'
    & $podman create --name cardo-haproxy --network cardo `
        -p 9088:9088 `
        -p 8404:8404 `
        docker.io/library/haproxy:3.0-alpine | Out-Null

    & $podman cp (Join-Path $repoRoot 'deploy\haproxy\haproxy.cfg') 'cardo-haproxy:/usr/local/etc/haproxy/haproxy.cfg'
}

if (Test-ContainerExists 'cardo-fault-proxy') {
    Start-Existing 'cardo-fault-proxy'
}
else {
    Write-Host '创建故障注入代理容器...'
    & $podman run -d --name cardo-fault-proxy --network cardo `
        -p 9281:9281 `
        -e 'FaultProxy__Target=http://cardo-apisix-b:9180' `
        -e 'FaultProxy__FailOnWrite=3' `
        cardo-fault-proxy:local | Out-Null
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

Write-Host '等待 APISIX B Admin API 就绪...'
$ready = $false
for ($i = 0; $i -lt 90; $i++) {
    $status = & curl.exe -s -m 2 -o NUL -w '%{http_code}' `
        -H 'X-API-KEY: cardo-dev-admin-key-b' `
        'http://127.0.0.1:9181/apisix/admin/routes' 2>$null
    if ($LASTEXITCODE -eq 0 -and $status -eq '200') {
        $ready = $true
        break
    }

    Start-Sleep -Seconds 1
}

if (-not $ready) {
    throw 'APISIX B Admin API 启动超时，请查看 podman logs cardo-apisix-b。'
}

Write-Host '启动 HAProxy...'
if (Test-ContainerRunning 'cardo-haproxy') {
    & $podman restart cardo-haproxy | Out-Null
}
else {
    & $podman start cardo-haproxy | Out-Null
}

Write-Host ''
Write-Host '依赖环境已就绪：'
Write-Host "  PostgreSQL   localhost:${PostgresPort}（库 cardo，用户 cardo / cardo）"
Write-Host '  Mailpit      SMTP localhost:1025，邮件查看 http://127.0.0.1:8025'
Write-Host '  etcd A/B     localhost:2379（仅供 APISIX 使用）'
Write-Host '  APISIX A     http://127.0.0.1:9080，Admin http://127.0.0.1:9180（cardo-dev-admin-key / cardo-dev-viewer-key）'
Write-Host '  APISIX B     http://127.0.0.1:9081，Admin http://127.0.0.1:9181（cardo-dev-admin-key-b / cardo-dev-viewer-key-b）'
Write-Host '  HAProxy      http://127.0.0.1:9088（统计 http://127.0.0.1:8404）'
Write-Host '  上游 A/B     cardo-upstream-a / cardo-upstream-b:8080'
Write-Host '  故障代理     http://127.0.0.1:9281（第 3 个写请求返回 500）
  ACME         Pebble https://127.0.0.1:14000/dir；DNS mock http://localhost:8080（Cloudflare v4 / Alidns 子集）'
Write-Host ''
Write-Host '启动控制面板：dotnet run --project src/Cardo.Host'
Write-Host '准备 bearer 压测令牌：pwsh tools/m2-seed-token.ps1'
Write-Host '演示：pwsh tools/m2-demo.ps1；压测：pwsh tools/m2-load.ps1'
