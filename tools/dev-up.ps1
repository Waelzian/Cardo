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

. (Join-Path $PSScriptRoot 'lib\DevSecrets.ps1')
$secrets = Initialize-CardoDevSecrets -RepoRoot $repoRoot
$dbPassword = $secrets['CARDO_DB_PASSWORD']
$adminKey = $secrets['CARDO_ADMIN_KEY']
$viewerKey = $secrets['CARDO_VIEWER_KEY']
$adminKeyB = $secrets['CARDO_ADMIN_KEY_B']
$viewerKeyB = $secrets['CARDO_VIEWER_KEY_B']
$etcdPassword = $secrets['CARDO_ETCD_ROOT_PASSWORD']
$redisPassword = $secrets['CARDO_REDIS_PASSWORD']
$clickhousePassword = $secrets['CARDO_CLICKHOUSE_PASSWORD']

if ([string]::IsNullOrWhiteSpace($etcdPassword)) {
    throw '缺少 CARDO_ETCD_ROOT_PASSWORD；请运行 tools/dev-secrets.ps1 生成。'
}

if ([string]::IsNullOrWhiteSpace($redisPassword)) {
    throw '缺少 CARDO_REDIS_PASSWORD；请运行 tools/dev-secrets.ps1 生成。'
}

if ([string]::IsNullOrWhiteSpace($clickhousePassword)) {
    throw '缺少 CARDO_CLICKHOUSE_PASSWORD；请运行 tools/dev-secrets.ps1 生成。'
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

# 容器访问宿主机（本机 IdP 监听 0.0.0.0）只能走 Podman/WSL 虚拟机默认网关。
function Get-HostGatewayAddress {
    $route = (& $podman machine ssh -- ip route 2>$null) -join "`n"
    if ($route -match 'default via (\S+)') {
        return $Matches[1]
    }

    throw '无法解析 Podman 虚拟机默认网关；容器无法访问宿主机 IdP。'
}

# Redis 只作令牌映射缓存：noeviction、不持久化；口令只在容器环境变量里。
# 固定 IP，避免 stop/start 后 IP 变化导致 APISIX 的 hosts 映射失效。
function Ensure-Redis {
    param(
        [string]$Password,
        [string]$Ip)

    if (Test-ContainerExists 'cardo-redis') {
        $currentEnv = (& $podman inspect cardo-redis --format '{{range .Config.Env}}{{println .}}{{end}}').Trim()
        $currentIp = (& $podman inspect cardo-redis --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}').Trim()
        if (-not $currentEnv.Contains("CARDO_REDIS_PASSWORD=$Password") -or $currentIp -ne $Ip) {
            Write-Host '重建 cardo-redis 以更新口令或固定 IP ...'
            & $podman rm -f cardo-redis | Out-Null
        }
    }

    if (-not (Test-ContainerExists 'cardo-redis')) {
        Write-Host '创建 Redis 容器...'
        & $podman run -d --name cardo-redis --network cardo --network-alias redis --ip $Ip `
            -p 127.0.0.1:6379:6379 `
            -e "CARDO_REDIS_PASSWORD=$Password" `
            --entrypoint sh `
            docker.io/library/redis:7.4-alpine `
            -c 'exec redis-server --requirepass "$CARDO_REDIS_PASSWORD" --maxmemory-policy noeviction --appendonly no' | Out-Null
    }
    else {
        Start-Existing 'cardo-redis'
    }

    for ($i = 0; $i -lt 40; $i++) {
        $pong = & $podman exec cardo-redis redis-cli --no-auth-warning -a $Password ping 2>$null
        if ($pong -match 'PONG') {
            return
        }

        Start-Sleep -Milliseconds 500
    }

    throw 'Redis 未就绪；请查看 podman logs cardo-redis。'
}

# etcd 默认匿名可写；首次启动后创建 root 用户并启用鉴权（幂等）。
# APISIX 通过 config.yaml 的 deployment.etcd.username/password 使用同一口令。
function Ensure-EtcdAuth([string]$Name) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $healthy = $false
        for ($i = 0; $i -lt 60; $i++) {
            $null = & $podman exec $Name etcdctl --user "root:$etcdPassword" endpoint health 2>&1
            if ($LASTEXITCODE -eq 0) {
                $healthy = $true
                break
            }
            $null = & $podman exec $Name etcdctl endpoint health 2>&1
            if ($LASTEXITCODE -eq 0) {
                $healthy = $true
                break
            }
            Start-Sleep -Milliseconds 500
        }
        if (-not $healthy) {
            throw "etcd $Name 未就绪。"
        }

        $status = (& $podman exec $Name etcdctl --user "root:$etcdPassword" auth status 2>&1) -join "`n"
        if ($status -match 'Authentication Status:\s*true') {
            return
        }

        # Auth is still off: create the root user, grant the root role, then enable.
        $null = & $podman exec $Name etcdctl user add "root:$etcdPassword" 2>&1
        $null = & $podman exec $Name etcdctl user grant-role root root 2>&1
        $null = & $podman exec $Name etcdctl auth enable 2>&1
        if ($LASTEXITCODE -ne 0) {
            throw "etcd $Name 启用鉴权失败；如数据卷已有其他 root 口令，请删除数据卷后重建。"
        }
    }
    finally {
        $ErrorActionPreference = $previous
    }
}

# 端口必须只发布到 127.0.0.1；旧容器带 0.0.0.0 绑定时重建（命名卷保留数据）。
function Test-LoopbackBound([string]$Name) {
    $bindings = (& $podman inspect $Name --format '{{json .HostConfig.PortBindings}}' 2>$null)
    if (-not $bindings -or $bindings -eq '{}') {
        return $true
    }

    return $bindings -notmatch '"HostIp":""|"HostIp":"0\.0\.0\.0"'
}

function Ensure-LoopbackBinding([string]$Name) {
    if ((Test-ContainerExists $Name) -and -not (Test-LoopbackBound $Name)) {
        Write-Host "重建 $Name 以把端口收敛到 127.0.0.1 ..."
        & $podman rm -f $Name | Out-Null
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

Ensure-LoopbackBinding 'cardo-postgres'
if (Test-ContainerExists 'cardo-postgres') {
    Start-Existing 'cardo-postgres'
}
else {
    Write-Host '创建 PostgreSQL 容器...'
    # 口令通过宿主机环境变量传入（-e NAME 不带值），不出现在进程参数中。
    $env:POSTGRES_PASSWORD = $dbPassword
    try {
        & $podman run -d --name cardo-postgres `
            -e POSTGRES_USER=cardo `
            -e POSTGRES_PASSWORD `
            -e POSTGRES_DB=cardo `
            --network cardo --network-alias cardo-postgres `
            -p "127.0.0.1:${PostgresPort}:5432" `
            -v cardo-pgdata:/var/lib/postgresql/data `
            docker.io/library/postgres:17 | Out-Null
    }
    finally {
        Remove-Item Env:POSTGRES_PASSWORD -ErrorAction SilentlyContinue
    }
}

# 旧容器可能没接入 cardo 网络；IdP/APISIX 通过容器名访问 PostgreSQL。
$pgNetworks = & $podman inspect cardo-postgres --format '{{range $name, $value := .NetworkSettings.Networks}}{{$name}} {{end}}'
if ($pgNetworks -notmatch '\bcardo\b') {
    & $podman network connect cardo cardo-postgres | Out-Null
}

Ensure-LoopbackBinding 'cardo-mailpit'
if (Test-ContainerExists 'cardo-mailpit') {
    Start-Existing 'cardo-mailpit'
}
else {
    Write-Host '创建 Mailpit 容器...'
    & $podman run -d --name cardo-mailpit `
        -p 127.0.0.1:1025:1025 `
        -p 127.0.0.1:8025:8025 `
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

Ensure-EtcdAuth 'cardo-etcd'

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
        [int]$MetricsHostPort,
        [string]$Ip,
        [string]$ConfigFile,
        [string]$HostGateway,
        [string]$RedisIp)

    # 每套 APISIX 使用独立随机密钥；容器只在创建时读取环境变量，变化时重建。
    $instanceAdminKey = if ($Name -eq 'cardo-apisix-b') { $adminKeyB } else { $adminKey }
    $instanceViewerKey = if ($Name -eq 'cardo-apisix-b') { $viewerKeyB } else { $viewerKey }
    $envArgs = @(
        '-e', "CARDO_ADMIN_KEY=$instanceAdminKey",
        '-e', "CARDO_VIEWER_KEY=$instanceViewerKey",
        '-e', 'CARDO_ETCD_ROOT_PASSWORD'
    )

    if (Test-ContainerExists $Name) {
        $current = (& $podman inspect $Name --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}').Trim()
        $published = (& $podman inspect $Name --format '{{json .HostConfig.PortBindings}}').Trim()
        $currentEnv = (& $podman inspect $Name --format '{{range .Config.Env}}{{println .}}{{end}}').Trim()
        $currentHosts = (& $podman inspect $Name --format '{{json .HostConfig.ExtraHosts}}').Trim()
        if ($current -ne $Ip `
                -or $published -notmatch "${SslPort}|${StreamPort}|${MetricsHostPort}" `
                -or -not $currentEnv.Contains("CARDO_ADMIN_KEY=$instanceAdminKey") `
                -or -not ($currentEnv -match 'CARDO_ETCD_ROOT_PASSWORD=') `
                -or -not $currentHosts.Contains($HostGateway) `
                -or -not $currentHosts.Contains($RedisIp)) {
            # APISIX 本身无状态，路由/上游都在 etcd，重建只换容器。
            Write-Host "重建 $Name 以固定 IP、端口、密钥与宿主机映射 ..."
            & $podman rm -f $Name | Out-Null
        }
    }

    if (-not (Test-ContainerExists $Name)) {
        Write-Host "创建 $Name ..."
        $env:CARDO_ETCD_ROOT_PASSWORD = $etcdPassword
        try {
            & $podman create --name $Name --network cardo --ip $Ip `
                @envArgs `
                --add-host "cardo-host:$HostGateway" `
                --add-host "redis:$RedisIp" `
                -p "127.0.0.1:${HttpPort}:${HttpPort}" `
                -p "127.0.0.1:${AdminHostPort}:9180" `
                -p "127.0.0.1:${SslPort}:${SslPort}" `
                -p "127.0.0.1:${StreamPort}:${StreamPort}" `
                -p "127.0.0.1:${MetricsHostPort}:9091" `
                docker.io/apache/apisix:3.21.0-debian | Out-Null
        }
        finally {
            Remove-Item Env:CARDO_ETCD_ROOT_PASSWORD -ErrorAction SilentlyContinue
        }
    }

    # Windows 下 bind mount 依赖 Podman 机器共享目录，统一用 cp 写入并重启，确保密钥生效。
    & $podman cp $ConfigFile "${Name}:/usr/local/apisix/conf/config.yaml"
    & $podman cp (Join-Path $repoRoot 'deploy\apisix\plugins\cardo-auth.lua') `
        "${Name}:/usr/local/apisix/apisix/plugins/cardo-auth.lua"
    & $podman cp (Join-Path $repoRoot 'deploy\apisix\plugins\cardo-auth-logger.lua') `
        "${Name}:/usr/local/apisix/apisix/plugins/cardo-auth-logger.lua"
    & $podman restart $Name | Out-Null
}

function Ensure-ClickHouse {
    param(
        [string]$Password
    )

    Ensure-LoopbackBinding 'cardo-clickhouse'

    if (Test-ContainerExists 'cardo-clickhouse') {
        Start-Existing 'cardo-clickhouse'
        $memory = (& $podman inspect cardo-clickhouse --format '{{.HostConfig.Memory}}').Trim()
        if ($memory -ne '1073741824') {
            Write-Host '调整 ClickHouse 容器内存上限为 1g ...'
            & $podman update --memory 1g cardo-clickhouse | Out-Null
        }
    }
    else {
        Write-Host '创建 ClickHouse 容器（网关日志，限制内存与后台线程）...'
        $env:CLICKHOUSE_PASSWORD = $Password
        try {
            & $podman create --name cardo-clickhouse --network cardo --network-alias clickhouse `
                -p "127.0.0.1:18123:8123" `
                -p "127.0.0.1:19000:9000" `
                --memory 1g --cpus 1.0 `
                -e CLICKHOUSE_USER=cardo `
                -e CLICKHOUSE_PASSWORD `
                -e CLICKHOUSE_DB=cardo `
                -e CLICKHOUSE_DEFAULT_ACCESS_MANAGEMENT=1 `
                -v cardo-clickhouse-data:/var/lib/clickhouse `
                docker.io/clickhouse/clickhouse-server:24.8 | Out-Null
        }
        finally {
            Remove-Item Env:CLICKHOUSE_PASSWORD -ErrorAction SilentlyContinue
        }
    }

    # 配置与初始化脚本随仓库更新；每次启动重新写入，初始化 SQL 本身幂等。
    & $podman cp (Join-Path $repoRoot 'deploy\clickhouse\limits.xml') `
        'cardo-clickhouse:/etc/clickhouse-server/config.d/limits.xml'
    & $podman cp (Join-Path $repoRoot 'deploy\clickhouse\init.sql') `
        'cardo-clickhouse:/docker-entrypoint-initdb.d/init.sql'

    Write-Host '启动 ClickHouse ...'
    & $podman restart cardo-clickhouse | Out-Null

    $ready = $false
    for ($i = 0; $i -lt 90; $i++) {
        $env:CLICKHOUSE_PASSWORD = $Password
        $previousErrorAction = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            & $podman exec -e CLICKHOUSE_PASSWORD cardo-clickhouse `
                sh -c 'clickhouse-client --user cardo --password "$CLICKHOUSE_PASSWORD" --query "SELECT 1"' *> $null
            $probeExit = $LASTEXITCODE
        }
        finally {
            $ErrorActionPreference = $previousErrorAction
            Remove-Item Env:CLICKHOUSE_PASSWORD -ErrorAction SilentlyContinue
        }

        if ($probeExit -eq 0) {
            $ready = $true
            break
        }

        Start-Sleep -Seconds 1
    }

    if (-not $ready) {
        throw 'ClickHouse 启动超时，请查看 podman logs cardo-clickhouse。'
    }

    # 已有数据卷不会重跑 docker-entrypoint-initdb.d；显式执行一次幂等建表。
    $env:CLICKHOUSE_PASSWORD = $Password
    try {
        Get-Content -Raw (Join-Path $repoRoot 'deploy\clickhouse\init.sql') |
            & $podman exec -i -e CLICKHOUSE_PASSWORD cardo-clickhouse `
                sh -c 'clickhouse-client --user cardo --password "$CLICKHOUSE_PASSWORD" --multiquery'
        if ($LASTEXITCODE -ne 0) {
            throw 'ClickHouse 初始化 SQL 执行失败。'
        }
    }
    finally {
        Remove-Item Env:CLICKHOUSE_PASSWORD -ErrorAction SilentlyContinue
    }
}

$hostGateway = Get-HostGatewayAddress
Write-Host "宿主机网关（容器访问 IdP）：$hostGateway"
$redisIp = Get-CardoAddress 210
Ensure-Redis -Password $redisPassword -Ip $redisIp
Ensure-ClickHouse -Password $clickhousePassword

Ensure-Apisix -Name 'cardo-apisix' -HttpPort 9080 -AdminHostPort 9180 `
    -SslPort 9443 -StreamPort 9100 -MetricsHostPort 9091 `
    -Ip (Get-CardoAddress 200) -ConfigFile (Join-Path $repoRoot 'deploy\apisix\config.yaml') `
    -HostGateway $hostGateway -RedisIp $redisIp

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

Ensure-EtcdAuth 'cardo-etcd-b'

Ensure-Apisix -Name 'cardo-apisix-b' -HttpPort 9081 -AdminHostPort 9181 `
    -SslPort 9444 -StreamPort 9101 -MetricsHostPort 9092 `
    -Ip (Get-CardoAddress 201) -ConfigFile (Join-Path $repoRoot 'deploy\apisix\config-b.yaml') `
    -HostGateway $hostGateway -RedisIp $redisIp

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
Ensure-LoopbackBinding 'cardo-challtestsrv'
if (Test-ContainerExists 'cardo-challtestsrv') {
    Start-Existing 'cardo-challtestsrv'
}
else {
    Write-Host '创建 challtestsrv 容器...'
    & $podman run -d --name cardo-challtestsrv --network cardo --network-alias challtestsrv `
        -p 127.0.0.1:8053:8053/udp `
        -p 127.0.0.1:8055:8055 `
        ghcr.io/letsencrypt/pebble-challtestsrv:latest `
        -dnsserver :8053 -management :8055 | Out-Null
}

Ensure-LoopbackBinding 'cardo-pebble'
if (-not (Test-ContainerExists 'cardo-pebble')) {
    Write-Host '创建 Pebble 容器...'
    & $podman create --name cardo-pebble --network cardo --network-alias pebble `
        -p 127.0.0.1:14000:14000 `
        -p 127.0.0.1:15000:15000 `
        ghcr.io/letsencrypt/pebble:latest `
        -config /test/config/pebble-config.json -dnsserver challtestsrv:8053 -strict | Out-Null
}

& $podman cp (Join-Path $repoRoot 'deploy\pebble\config.json') 'cardo-pebble:/test/config/pebble-config.json'
Start-Existing 'cardo-pebble'

Ensure-Image 'cardo-dns-mock:local' (Join-Path $repoRoot 'samples\dns-provider-mock')

Ensure-LoopbackBinding 'cardo-dns-mock'
if (Test-ContainerExists 'cardo-dns-mock') {
    Start-Existing 'cardo-dns-mock'
}
else {
    Write-Host '创建 DNS mock 容器...'
    & $podman run -d --name cardo-dns-mock --network cardo --network-alias dns-mock `
        -p 127.0.0.1:8080:8080 `
        -e 'ASPNETCORE_URLS=http://0.0.0.0:8080' `
        -e 'DNS_MOCK_ZONES=example.test' `
        -e 'DNS_MOCK_CHALLTESTSRV=http://challtestsrv:8055' `
        cardo-dns-mock:local | Out-Null
}

Ensure-LoopbackBinding 'cardo-haproxy'
if (Test-ContainerExists 'cardo-haproxy') {
    # 启动推迟到 APISIX 就绪之后：否则健康检查会在 APISIX 重启期间把后端判死。
    Write-Host 'HAProxy 容器已就绪，稍后启动。'
}
else {
    Write-Host '创建 HAProxy 容器...'
    & $podman create --name cardo-haproxy --network cardo `
        -p 127.0.0.1:9088:9088 `
        -p 127.0.0.1:8404:8404 `
        docker.io/library/haproxy:3.0-alpine | Out-Null

    & $podman cp (Join-Path $repoRoot 'deploy\haproxy\haproxy.cfg') 'cardo-haproxy:/usr/local/etc/haproxy/haproxy.cfg'
}

Ensure-LoopbackBinding 'cardo-fault-proxy'
if (Test-ContainerExists 'cardo-fault-proxy') {
    Start-Existing 'cardo-fault-proxy'
}
else {
    Write-Host '创建故障注入代理容器...'
    & $podman run -d --name cardo-fault-proxy --network cardo `
        -p 127.0.0.1:9281:9281 `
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

# 已有数据卷可能带着旧口令；每次启动对齐到 dev.env，避免脚本与容器口令不一致。
# SQL 从 stdin 传入，避免口令出现在 psql 命令行参数。
"ALTER USER cardo WITH PASSWORD '$dbPassword';" | & $podman exec -i cardo-postgres psql -U cardo -d cardo *> $null
if ($LASTEXITCODE -ne 0) {
    throw 'PostgreSQL 口令同步失败。'
}

# 身份库独立于控制面库；首次启动时创建，已存在则跳过。
$idpDbExists = (& $podman exec cardo-postgres psql -U cardo -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname='cardo_idp'").Trim()
if ($idpDbExists -ne '1') {
    Write-Host '创建身份库 cardo_idp ...'
    & $podman exec cardo-postgres psql -U cardo -d postgres -c 'CREATE DATABASE cardo_idp OWNER cardo' | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw '创建 cardo_idp 失败。'
    }
}

Write-Host '等待 etcd 就绪...'
$ready = $false
for ($i = 0; $i -lt 60; $i++) {
    $null = & $podman exec cardo-etcd etcdctl --user "root:$etcdPassword" endpoint health 2>&1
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
        -H "X-API-KEY: $adminKey" `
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
        -H "X-API-KEY: $adminKeyB" `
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
Write-Host "  PostgreSQL   localhost:${PostgresPort}（库 cardo，用户 cardo，口令见 deploy/secrets/dev.env）"
Write-Host '  Mailpit      SMTP localhost:1025，邮件查看 http://127.0.0.1:8025'
Write-Host '  etcd A/B     localhost:2379（仅供 APISIX 使用）'
Write-Host '  Redis        localhost:6379（cardo-auth 令牌映射；noeviction）'
Write-Host '  宿主机网关   容器内 cardo-host 指向 IdP'
Write-Host '  APISIX A     http://127.0.0.1:9080，Admin http://127.0.0.1:9180（密钥见 dev.env 的 CARDO_ADMIN_KEY / CARDO_VIEWER_KEY）'
Write-Host '  APISIX B     http://127.0.0.1:9081，Admin http://127.0.0.1:9181（密钥见 dev.env 的 CARDO_ADMIN_KEY_B / CARDO_VIEWER_KEY_B）'
Write-Host '  HAProxy      http://127.0.0.1:9088（统计 http://127.0.0.1:8404）'
Write-Host '  上游 A/B     cardo-upstream-a / cardo-upstream-b:8080'
Write-Host '  故障代理     http://127.0.0.1:9281（第 3 个写请求返回 500）
  ACME         Pebble https://127.0.0.1:14000/dir；DNS mock http://localhost:8080（Cloudflare v4 / Alidns 子集）'
Write-Host ''
Write-Host '启动控制面板：dotnet run --project src/Cardo.Host'
Write-Host '准备 bearer 压测令牌：pwsh tools/m2-seed-token.ps1'
Write-Host '演示：pwsh tools/m2-demo.ps1；压测：pwsh tools/m2-load.ps1'
