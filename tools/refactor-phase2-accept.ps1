param(
    [string]$PanelBase = 'http://localhost:5080',
    [string]$IdpBase = 'http://localhost:5081',
    [string]$ApisixAdmin = 'http://localhost:9180',
    [string]$ApisixDataPlane = 'http://localhost:9080'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$secretsPath = Join-Path $repoRoot 'deploy\secrets\dev.env'
if (-not (Test-Path $secretsPath)) {
    throw "缺少 $secretsPath；请先运行 tools/dev-start.ps1。"
}

$secrets = @{}
foreach ($line in Get-Content $secretsPath) {
    if ($line -match '^\s*([A-Za-z0-9_]+)\s*=\s*(.*)\s*$') {
        $secrets[$Matches[1]] = $Matches[2]
    }
}

$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    throw "未找到 Podman：$podman。"
}

$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

function Assert-Cardo([bool]$Condition, [string]$Name, $Detail = $null) {
    if (-not $Condition) {
        $text = if ($Detail) { $Detail | ConvertTo-Json -Depth 8 -Compress } else { '' }
        throw "验收失败：$Name $text"
    }

    Write-Host "  [PASS] $Name"
}

function Invoke-Cardo {
    param(
        [string]$Method,
        [string]$Path,
        $Body = $null
    )

    $params = @{
        Uri        = "$PanelBase$Path"
        Method     = $Method
        WebSession = $session
        Headers    = @{ 'X-Requested-With' = 'cardo-console' }
    }

    if ($null -ne $Body) {
        $json = $Body | ConvertTo-Json -Depth 20 -Compress
        $params.ContentType = 'application/json'
        $params.Body = [System.Text.Encoding]::UTF8.GetBytes($json)
    }

    try {
        return Invoke-RestMethod @params
    }
    catch {
        $detail = $_.ErrorDetails.Message
        if (-not $detail -and $_.Exception.Response) {
            $stream = $_.Exception.Response.GetResponseStream()
            $reader = New-Object System.IO.StreamReader($stream)
            $detail = $reader.ReadToEnd()
        }

        throw "$Method $Path 失败：$($_.Exception.Message) $detail"
    }
}

function Connect-BreakGlass {
    $password = $secrets['CARDO_BREAK_GLASS_PASSWORD']
    if ([string]::IsNullOrWhiteSpace($password)) {
        throw '缺少 CARDO_BREAK_GLASS_PASSWORD；请运行 tools/dev-secrets.ps1。'
    }

    $body = @{ password = $password } | ConvertTo-Json
    $response = Invoke-WebRequest -UseBasicParsing `
        -Uri "$PanelBase/auth/break-glass" `
        -Method Post `
        -ContentType 'application/json' `
        -Body $body `
        -WebSession $session

    $raw = [string]$response.Headers['Set-Cookie']
    $match = [regex]::Match($raw, 'cardo\.panel=([^;]+)')
    if (-not $match.Success) {
        throw 'break-glass 登录没有返回 cardo.panel Cookie。'
    }

    $cookie = New-Object System.Net.Cookie('cardo.panel', $match.Groups[1].Value, '/', ([Uri]$PanelBase).Host)
    $cookie.Secure = $false
    $session.Cookies.Add($cookie)
    Write-Host '  已使用 break-glass 建立面板会话。'
}

function Ensure-MetricsRoute {
    $body = @{
        uri     = '/phase2/metrics'
        plugins = @{
            'public-api' = @{ uri = '/apisix/plugin-api/cardo-auth/metrics' }
        }
    } | ConvertTo-Json -Depth 6 -Compress

    Invoke-RestMethod -Method Put `
        -Uri "$ApisixAdmin/apisix/admin/routes/cardo-prometheus" `
        -Headers @{ 'X-API-KEY' = $secrets['CARDO_ADMIN_KEY'] } `
        -ContentType 'application/json' `
        -Body $body | Out-Null
}

function Ensure-Environment {
    $list = Invoke-Cardo GET '/api/gateway/environments'
    $existing = $list.items | Where-Object { $_.name -eq 'Phase 2 验收' } | Select-Object -First 1
    if ($existing) {
        return $existing
    }

    return Invoke-Cardo POST '/api/gateway/environments' @{
        name        = 'Phase 2 验收'
        description = 'cardo-auth 热路径自动验收环境'
        sortOrder   = 90
    }
}

function Ensure-Deployment([string]$EnvironmentId) {
    $list = Invoke-Cardo GET "/api/gateway/environments/$EnvironmentId/deployments?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'cardo-auth 验收' } | Select-Object -First 1
    if ($existing) {
        return $existing
    }

    return Invoke-Cardo POST "/api/gateway/environments/$EnvironmentId/deployments" @{
        name         = 'cardo-auth 验收'
        adminUrl     = 'http://localhost:9180'
        dataPlaneUrl = 'http://localhost:9080'
        adminKey     = $secrets['CARDO_ADMIN_KEY']
        viewerKey    = $secrets['CARDO_VIEWER_KEY']
        sortOrder    = 90
    }
}

function Ensure-Application([string]$DeploymentId) {
    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/applications?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'phase2-orders' } | Select-Object -First 1
    if ($existing) {
        return $existing
    }

    return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/applications" @{
        name               = 'phase2-orders'
        description        = 'cardo-auth 验收应用'
        resourceIdentifier = 'urn:cardo:resource:orders'
        enabled            = $true
    }
}

function Ensure-Cluster([string]$DeploymentId) {
    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/clusters?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'phase2-upstream' } | Select-Object -First 1

    if (-not $existing) {
        $existing = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/clusters" @{
            name                 = 'phase2-upstream'
            description          = 'cardo-auth 验收上游'
            scheme               = 'http'
            lbType               = 'roundrobin'
            passHost             = 'node'
            connectTimeout       = 6
            sendTimeout          = 60
            readTimeout          = 60
            retries              = 1
            healthCheckEnabled   = $false
            healthCheckPath      = '/'
            healthCheckInterval  = 5
            healthCheckTimeout   = 3
            healthCheckHealthy   = 2
            healthCheckUnhealthy = 3
            passiveHealthCheckEnabled = $false
            passiveHealthyHttpStatuses = @(200, 201, 204)
            passiveUnhealthyHttpStatuses = @(500, 502, 503, 504)
            passiveHealthySuccesses = 5
            passiveUnhealthyHttpFailures = 5
            passiveUnhealthyTcpFailures = 5
            passiveUnhealthyTimeouts = 5
            keepalivePoolSize = 64
            keepalivePoolIdleTimeout = 60
            keepalivePoolRequests = 1000
            warmUpEnabled = $false
            warmUpSeconds = 60
            warmUpMinWeightPercent = 10
        }
    }

    $detail = Invoke-Cardo GET "/api/gateway/clusters/$($existing.id)"
    if (($detail.destinations | Where-Object { $_.host -eq 'upstream-a' -and $_.port -eq 8080 }).Count -eq 0) {
        Invoke-Cardo POST "/api/gateway/clusters/$($existing.id)/destinations" @{
            host    = 'upstream-a'
            port    = 8080
            weight  = 1
            enabled = $true
        } | Out-Null
    }

    return $detail
}

function Ensure-Route([string]$DeploymentId, [string]$ApplicationId, [string]$ClusterId) {
    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/routes?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'phase2-orders' } | Select-Object -First 1

    $payload = @{
        kind              = 'http'
        applicationId     = $ApplicationId
        name              = 'phase2-orders'
        description       = 'cardo-auth Phase 2 验收路由'
        hosts             = @()
        paths             = @(@{ value = '/phase2/compiled'; type = 'prefix' })
        vars              = @()
        remoteAddrs       = @()
        methods           = @('GET', 'POST')
        methodScopes      = @{ GET = @('orders.read'); POST = @('orders.write') }
        priority          = 80
        enableWebsocket   = $false
        protection        = 'bearer'
        upstreamClusterId = $ClusterId
        trafficSplit      = $null
        consumerBinding   = $null
        serverAddr        = $null
        serverPort        = $null
        remoteAddr        = $null
        sni               = $null
        snis              = @()
        tlsPassthrough    = $false
        plugins           = @{}
        enabled           = $true
    }

    if (-not $existing) {
        return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/routes" $payload
    }

    $detail = Invoke-Cardo GET "/api/gateway/routes/$($existing.id)"
    $routeMatches = ($detail.protection -eq 'bearer') -and
        ($detail.methodScopes.GET -contains 'orders.read') -and
        ($detail.methodScopes.POST -contains 'orders.write') -and
        ($detail.upstreamClusterId -eq $ClusterId)
    if ($routeMatches) {
        return $detail
    }

    return Invoke-Cardo PUT "/api/gateway/routes/$($existing.id)" @{
        route   = $payload
        version = $detail.version
    }
}

function Publish([string]$DeploymentId) {
    try {
        $release = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/releases" @{
            note = 'Phase 2 cardo-auth acceptance'
        }
    }
    catch {
        if ($_.Exception.Message -match 'no_changes') {
            $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/releases?pageSize=20"
            $converged = $list.items | Where-Object { $_.status -eq 'converged' } | Select-Object -First 1
            if ($converged) {
                Write-Host '  草稿与运行时一致，复用最近一次 converged 发布。'
                return Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/releases/$($converged.id)"
            }
        }

        throw
    }

    for ($i = 0; $i -lt 60; $i++) {
        $detail = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/releases/$($release.id)"
        $status = $detail.summary.status
        if ($status -notin @('queued', 'applying')) {
            if ($status -ne 'converged') {
                $blocking = $detail.validation.blocking | ConvertTo-Json -Depth 8 -Compress
                throw "发布未收敛：$status $($detail.summary.failureSummary) $blocking"
            }

            return $detail
        }

        Start-Sleep -Seconds 1
    }

    throw '发布超时未收敛。'
}

function Seed-IdpToken([string]$RawToken) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($RawToken))
    }
    finally {
        $sha.Dispose()
    }

    $hash = ([System.BitConverter]::ToString($bytes)).Replace('-', '').ToLowerInvariant()

    $sql = @"
INSERT INTO oidc.resources (id, identifier, display_name, enabled, include_email_claim, include_groups_claim, created_at, updated_at)
VALUES ('11111111-1111-4111-8111-111111111111', 'urn:cardo:resource:orders', 'Orders API', true, false, false, now(), now())
ON CONFLICT (identifier) DO UPDATE SET enabled = true, updated_at = now();
INSERT INTO oidc.scopes (id, name, resource_id, display_name, is_builtin, created_at, updated_at)
SELECT '22222222-2222-4222-8222-222222222222', 'orders.read', id, 'Read orders', false, now(), now()
FROM oidc.resources r
WHERE r.identifier = 'urn:cardo:resource:orders'
  AND NOT EXISTS (SELECT 1 FROM oidc.scopes s WHERE s.resource_id = r.id AND s.name = 'orders.read');
INSERT INTO oidc.scopes (id, name, resource_id, display_name, is_builtin, created_at, updated_at)
SELECT '22222222-2222-4222-8222-222222222223', 'orders.write', id, 'Write orders', false, now(), now()
FROM oidc.resources r
WHERE r.identifier = 'urn:cardo:resource:orders'
  AND NOT EXISTS (SELECT 1 FROM oidc.scopes s WHERE s.resource_id = r.id AND s.name = 'orders.write');
INSERT INTO identity.access_tokens (id, token_hash, client_id, resource_identifier, scope, source, created_at, expires_at)
VALUES (gen_random_uuid(), '$hash', 'cardo-control-plane', 'urn:cardo:resource:orders', 'orders.read', 'client_credentials', now(), now() + interval '1 hour');
"@

    $sql | & $podman exec -i cardo-postgres psql -U cardo -d cardo_idp -v ON_ERROR_STOP=1 | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw '写入 IdP 验收令牌失败。'
    }

    return $hash
}

function Invoke-DataPlane([string]$Token) {
    $params = @{
        Uri     = "$ApisixDataPlane/phase2/compiled/1"
        Method  = 'Get'
        Headers = @{}
    }

    if ($Token) {
        $params.Headers['Authorization'] = "Bearer $Token"
    }

    try {
        return Invoke-WebRequest -UseBasicParsing @params
    }
    catch {
        if ($_.Exception.Response) {
            return $_.Exception.Response
        }

        throw
    }
}

function Get-StatusCode($Response) {
    if ($Response -is [System.Net.HttpWebResponse]) {
        return [int]$Response.StatusCode
    }

    return [int]$Response.StatusCode
}

Write-Host '== Phase 2 验收：cardo-auth 热路径 =='
Connect-BreakGlass
Ensure-MetricsRoute

# IdP 资源目录有 30 秒缓存；先写资源与 Scope，再等待缓存过期后创建路由/发布。
$rawToken = 'cardo-phase2-accept-' + [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
$tokenHash = Seed-IdpToken $rawToken
Write-Host '  等待资源目录缓存刷新（30s）...'
Start-Sleep -Seconds 31

$environment = Ensure-Environment
$deployment = Ensure-Deployment $environment.id
Write-Host "  部署 $($deployment.name) / $($deployment.id)"

$application = Ensure-Application $deployment.id
$cluster = Ensure-Cluster $deployment.id
$route = Ensure-Route $deployment.id $application.id $cluster.id
Write-Host "  路由 $($route.name) / $($route.id)"

$release = Publish $deployment.id
Write-Host "  发布收敛，release=$($release.summary.id)"

# ---------------------------------------------------------------- APISIX 路由
$adminHeaders = @{ 'X-API-KEY' = $secrets['CARDO_ADMIN_KEY'] }
$apisixRoute = Invoke-RestMethod -Uri "$ApisixAdmin/apisix/admin/routes/$($route.id)" -Headers $adminHeaders
$plugins = $apisixRoute.value.plugins
Assert-Cardo ($null -ne $plugins.'cardo-auth') '路由包含 cardo-auth 插件'
Assert-Cardo ($null -eq $plugins.'forward-auth') '路由不再生成 forward-auth'
Assert-Cardo ($plugins.'cardo-auth'.resource -eq 'urn:cardo:resource:orders') 'cardo-auth resource 正确'
Assert-Cardo ($plugins.'cardo-auth'.method_scopes.GET -contains 'orders.read') 'GET Scope 写入插件配置'
Assert-Cardo ($plugins.'cardo-auth'.method_scopes.POST -contains 'orders.write') 'POST Scope 写入插件配置'
Assert-Cardo ($plugins.'cardo-auth'.idp.url -match '/api/internal/tokens/resolve$') 'resolve 地址已编译'

# ---------------------------------------------------------------- Redis 命中
$first = Invoke-DataPlane $rawToken
$firstStatus = Get-StatusCode $first
$firstBody = $first.Content | ConvertFrom-Json
Assert-Cardo ($firstStatus -eq 200) '首次请求放行'
Assert-Cardo ($firstBody.tokenKind -eq 'jwt') '上游收到内部 JWT'

$redisArgs = @('exec', 'cardo-redis', 'redis-cli', '--no-auth-warning', '-a', $secrets['CARDO_REDIS_PASSWORD'], 'HMGET', "cardo:tok:$tokenHash", 'jwt', 'ver')
$redis = & $podman @redisArgs
Assert-Cardo ($redis.Count -ge 2 -and $redis[0] -ne '') 'Redis 已写入映射'
Assert-Cardo ($redis[1] -match '^\d+$') '映射包含 ver'

$second = Invoke-DataPlane $rawToken
Assert-Cardo ((Get-StatusCode $second) -eq 200) '第二次请求 Redis 命中'

# ---------------------------------------------------------------- 拒绝语义
$missing = Invoke-DataPlane $null
Assert-Cardo ((Get-StatusCode $missing) -eq 401) '缺少令牌返回 401'

$post = $null
$postStatus = 0
try {
    $post = Invoke-WebRequest -UseBasicParsing -Uri "$ApisixDataPlane/phase2/compiled/1" -Method Post -Headers @{ Authorization = "Bearer $rawToken" }
    $postStatus = [int]$post.StatusCode
}
catch {
    if ($_.Exception.Response) {
        $postStatus = [int]$_.Exception.Response.StatusCode
    }
}

Assert-Cardo ($postStatus -eq 403) 'Scope 不足返回 403'

$bad = Invoke-DataPlane 'not-a-real-token'
Assert-Cardo ((Get-StatusCode $bad) -eq 401) '未知令牌返回 401'

# ---------------------------------------------------------------- 撤销墓碑
$revokeBody = @{
    client_id     = 'cardo-control-plane'
    client_secret = $secrets['CARDO_PANEL_CLIENT_SECRET']
    token         = $rawToken
}
$revokeForm = (($revokeBody.GetEnumerator() | ForEach-Object {
    "$([Uri]::EscapeDataString($_.Key))=$([Uri]::EscapeDataString([string]$_.Value))"
}) -join '&')
$revoke = Invoke-WebRequest -UseBasicParsing `
    -Uri "$IdpBase/connect/revocation" `
    -Method Post `
    -ContentType 'application/x-www-form-urlencoded' `
    -Body $revokeForm
Assert-Cardo ([int]$revoke.StatusCode -eq 200) 'IdP 撤销成功'

$afterRevoke = Invoke-DataPlane $rawToken
Assert-Cardo ((Get-StatusCode $afterRevoke) -eq 401) '撤销后立即 401（墓碑生效）'

$tombstone = & $podman exec cardo-redis redis-cli --no-auth-warning -a $secrets['CARDO_REDIS_PASSWORD'] EXISTS "cardo:tok:$tokenHash`:rev"
Assert-Cardo ($tombstone -eq '1') 'Redis 墓碑存在'

# ---------------------------------------------------------------- 指标
$metrics = Invoke-WebRequest -UseBasicParsing -Uri "$ApisixDataPlane/phase2/metrics"
Assert-Cardo ([int]$metrics.StatusCode -eq 200) '指标端点可用'
Assert-Cardo ($metrics.Content -match 'cardo_auth_requests_total') 'cardo-auth 指标已暴露'

Write-Host ''
Write-Host 'Phase 2 自动验收完成。'
Write-Host "  部署 $($deployment.name)"
Write-Host "  路由 $($route.name)"
Write-Host "  Redis 映射键 cardo:tok:$tokenHash"
