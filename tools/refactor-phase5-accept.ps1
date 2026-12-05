param(
    [string]$PanelBase = 'http://localhost:5080',
    [string]$ApisixAdmin = 'http://127.0.0.1:9180',
    [string]$ClickHouseHttp = 'http://127.0.0.1:18123',
    [switch]$Reset,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$secretsPath = Join-Path $repoRoot 'deploy\secrets\dev.env'
if (-not (Test-Path $secretsPath)) {
    throw "缺少 $secretsPath；请先运行 tools/dev-up.ps1 与 tools/dev-start.ps1。"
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
        $params.ContentType = 'application/json'
        $params.Body = [System.Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 20 -Compress))
    }

    Invoke-RestMethod @params
}

function Get-CardoStatus {
    param([string]$Path)

    try {
        $response = Invoke-WebRequest -UseBasicParsing -Uri "$PanelBase$Path" `
            -WebSession $session -Headers @{ 'X-Requested-With' = 'cardo-console' } `
            -SkipHttpErrorCheck
        return [int]$response.StatusCode
    }
    catch {
        if ($_.Exception.Response) {
            return [int]$_.Exception.Response.StatusCode
        }

        throw
    }
}

function Connect-BreakGlass {
    $password = $secrets['CARDO_BREAK_GLASS_PASSWORD']
    $body = @{ password = $password } | ConvertTo-Json
    $response = Invoke-WebRequest -UseBasicParsing `
        -Uri "$PanelBase/auth/break-glass" `
        -Method Post `
        -ContentType 'application/json' `
        -Body $body `
        -WebSession $session

    $match = [regex]::Match([string]$response.Headers['Set-Cookie'], 'cardo\.panel=([^;]+)')
    if (-not $match.Success) {
        throw 'break-glass 登录没有返回 cardo.panel Cookie。'
    }

    $cookie = New-Object System.Net.Cookie('cardo.panel', $match.Groups[1].Value, '/', ([Uri]$PanelBase).Host)
    $cookie.Secure = $false
    $session.Cookies.Add($cookie)
}

function Invoke-Admin {
    param(
        [string]$Method,
        [string]$Path
    )

    Invoke-RestMethod -Uri "$ApisixAdmin$Path" -Method $Method `
        -Headers @{ 'X-API-KEY' = $secrets['CARDO_ADMIN_KEY'] } `
        -ContentType 'application/json'
}

function Invoke-Psql {
    param(
        [string]$Database,
        [string]$Query
    )

    $env:PGPASSWORD = $secrets['CARDO_DB_PASSWORD']
    try {
        $result = & $podman exec -e PGPASSWORD cardo-postgres psql -U cardo -d $Database -tAc $Query
        return ($result | Out-String).Trim()
    }
    finally {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    }
}

function Invoke-ClickHouse {
    param([string]$Query)

    $env:CLICKHOUSE_PASSWORD = $secrets['CARDO_CLICKHOUSE_PASSWORD']
    try {
        $result = & $podman exec -e CLICKHOUSE_PASSWORD cardo-clickhouse `
            sh -c 'clickhouse-client --user cardo --password "$CLICKHOUSE_PASSWORD" --max_memory_usage=134217728 --query "$0"' $Query
        return ($result | Out-String).Trim()
    }
    finally {
        Remove-Item Env:CLICKHOUSE_PASSWORD -ErrorAction SilentlyContinue
    }
}

function Ensure-IdpResource {
    $exists = Invoke-Psql 'cardo_idp' "SELECT count(*) FROM oidc.resources WHERE identifier = 'urn:cardo:resource:orders'"
    if ($exists -eq '0') {
        Invoke-Psql 'cardo_idp' @'
INSERT INTO oidc.resources (id, identifier, display_name, enabled, include_email_claim, include_groups_claim, created_at, updated_at)
VALUES ('11111111-1111-4111-8111-111111111111', 'urn:cardo:resource:orders', 'Orders API', true, false, false, now(), now());
INSERT INTO oidc.scopes (id, name, resource_id, display_name, is_builtin, created_at, updated_at)
SELECT '22222222-2222-4222-8222-222222222222', 'orders.read', id, 'Read orders', false, now(), now()
FROM oidc.resources WHERE identifier = 'urn:cardo:resource:orders';
'@ | Out-Null
    }
}

function Ensure-Deployment {
    $registry = Invoke-Cardo GET '/api/gateway/registry?pageSize=100'
    $entry = $registry.items | Where-Object {
        $_.adminUrl -eq 'http://127.0.0.1:9180' -and $_.kind -eq 'managed'
    } | Select-Object -First 1
    if ($entry) {
        return $entry.id
    }

    $envList = Invoke-Cardo GET '/api/gateway/environments?pageSize=100'
    $environment = $envList.items | Where-Object { $_.name -eq 'Phase 5 验收' } | Select-Object -First 1
    if (-not $environment) {
        $environment = Invoke-Cardo POST '/api/gateway/environments' @{
            name = 'Phase 5 验收'; description = '审计与可观测验收环境'; sortOrder = 96
        }
    }

    $deployment = Invoke-Cardo POST "/api/gateway/environments/$($environment.id)/deployments" @{
        name = 'Phase 5 验收网关'
        adminUrl = 'http://127.0.0.1:9180'
        dataPlaneUrl = 'http://localhost:9080'
        adminKey = $secrets['CARDO_ADMIN_KEY']
        viewerKey = $secrets['CARDO_VIEWER_KEY']
        sortOrder = 96
        kind = 'managed'
        certificatePushEnabled = $false
        cardoAuthVersion = '0.1'
    }
    return $deployment.id
}

function Ensure-Application {
    param([string]$DeploymentId)

    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/applications?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'phase5-audit' } | Select-Object -First 1
    if ($existing) {
        return $existing
    }

    return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/applications" @{
        name = 'phase5-audit'
        description = 'Phase 5 审计验收应用'
        resourceIdentifier = 'urn:cardo:resource:orders'
        enabled = $true
    }
}

function Ensure-Cluster {
    param([string]$DeploymentId)

    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/clusters?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'phase5-upstream' } | Select-Object -First 1
    if (-not $existing) {
        $existing = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/clusters" @{
            name = 'phase5-upstream'
            description = 'Phase 5 审计验收上游'
            scheme = 'http'
            lbType = 'roundrobin'
            passHost = 'node'
            connectTimeout = 6
            sendTimeout = 60
            readTimeout = 60
            retries = 1
            healthCheckEnabled = $false
            healthCheckPath = '/'
            healthCheckInterval = 5
            healthCheckTimeout = 3
            healthCheckHealthy = 2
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
            host = 'upstream-a'; port = 8080; weight = 1; enabled = $true
        } | Out-Null
    }

    return $detail
}

function Ensure-Route {
    param(
        [string]$DeploymentId,
        [string]$ApplicationId,
        [string]$ClusterId
    )

    $payload = @{
        kind = 'http'
        applicationId = $ApplicationId
        name = 'phase5-audit-route'
        description = 'Phase 5 审计日志验收路由'
        hosts = @()
        paths = @(@{ value = '/phase5/audit'; type = 'prefix' })
        vars = @()
        remoteAddrs = @()
        methods = @('GET')
        methodScopes = @{ GET = @('orders.read') }
        priority = 90
        enableWebsocket = $false
        protection = 'bearer'
        upstreamClusterId = $ClusterId
        trafficSplit = $null
        consumerBinding = $null
        serverAddr = $null
        serverPort = $null
        remoteAddr = $null
        sni = $null
        snis = @()
        tlsPassthrough = $false
        plugins = @{}
        enabled = $true
    }

    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/routes?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'phase5-audit-route' } | Select-Object -First 1
    if (-not $existing) {
        return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/routes" $payload
    }

    $detail = Invoke-Cardo GET "/api/gateway/routes/$($existing.id)"
    if ($detail.protection -eq 'bearer' -and $detail.upstreamClusterId -eq $ClusterId) {
        return $detail
    }

    return Invoke-Cardo PUT "/api/gateway/routes/$($existing.id)" @{ route = $payload; version = $detail.version }
}

function Publish-Route {
    param([string]$DeploymentId)

    try {
        $release = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/releases" @{ note = 'Phase 5 审计与可观测验收' }
    }
    catch {
        $raw = $_.ErrorDetails.Message
        if ($raw) {
            $parsed = $raw | ConvertFrom-Json
            if ($parsed.code -eq 'no_changes') {
                Write-Host '  草稿与运行时一致，跳过发布'
                return
            }
        }

        throw
    }

    for ($i = 0; $i -lt 90; $i++) {
        $detail = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/releases/$($release.id)"
        if ($detail.summary.status -notin @('queued', 'applying')) {
            Assert-Cardo ($detail.summary.status -eq 'converged') '网关发布收敛' $detail.summary
            return
        }
        Start-Sleep -Seconds 1
    }

    throw '发布 90 秒内未收敛。'
}

Write-Host '==> Phase 5 审计与可观测验收'
if (-not $SkipBuild) {
    Write-Host '==> 构建解决方案'
    & dotnet build (Join-Path $repoRoot 'Cardo.slnx') --nologo --disable-build-servers
    if ($LASTEXITCODE -ne 0) { throw '构建失败。' }
}

Write-Host '==> 0. 健康检查'
$hostHealth = Invoke-WebRequest -UseBasicParsing -Uri "$PanelBase/health"
$idpHealth = Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:5081/health'
Assert-Cardo ($hostHealth.StatusCode -eq 200) 'Control Plane 健康'
Assert-Cardo ($idpHealth.StatusCode -eq 200) 'IdP 健康'
$chReady = Invoke-ClickHouse 'SELECT 1'
Assert-Cardo ($chReady -eq '1') 'ClickHouse 可用'

Write-Host '==> 1. 登录并准备网关'
Connect-BreakGlass
Ensure-IdpResource
$deploymentId = Ensure-Deployment
$deployment = Invoke-Cardo GET "/api/gateway/deployments/$deploymentId"
$deploymentName = $deployment.summary.name
Write-Host "  部署 $deploymentName ($deploymentId)"

$app = Ensure-Application $deploymentId
$cluster = Ensure-Cluster $deploymentId
Ensure-Route $deploymentId $app.id $cluster.id | Out-Null
Publish-Route $deploymentId

Write-Host '==> 2. 三源查询与查询审计'
$sources = Invoke-Cardo GET '/api/security-audit/sources'
$operationsSource = $sources.items | Where-Object { $_.source -eq 'operations' }
$identitySource = $sources.items | Where-Object { $_.source -eq 'identity' }
$gatewaySource = $sources.items | Where-Object { $_.source -eq 'gateway' }
Assert-Cardo ($operationsSource.available -eq $true) 'operations 源可用'
Assert-Cardo ($identitySource.available -eq $true) 'identity 源可用'
Assert-Cardo ($gatewaySource.available -eq $true) 'gateway 源可用'
Assert-Cardo ($gatewaySource.coverage -eq 'sampled') 'gateway source coverage=sampled'
Assert-Cardo ($gatewaySource.retentionDays -eq 30) 'gateway retentionDays=30'

$operations = Invoke-Cardo GET '/api/security-audit/operations?limit=3'
Assert-Cardo ($operations.source -eq 'operations' -and $operations.schemaVersion -eq 1) 'operations 统一信封'
Assert-Cardo ($operations.items.Count -gt 0) 'operations 有数据'
Assert-Cardo ($operations.coverage -eq 'complete') 'operations coverage=complete'

$identity = Invoke-Cardo GET '/api/security-audit/identity?limit=3'
Assert-Cardo ($identity.source -eq 'identity' -and $identity.schemaVersion -eq 1) 'identity 统一信封'
Assert-Cardo ($identity.items.Count -gt 0) 'identity 有数据'

Start-Sleep -Seconds 1
$queryAudit = Invoke-Cardo GET '/api/security-audit/operations?action=security_audit.queried&limit=5'
Assert-Cardo ($queryAudit.items.Count -gt 0) '查询审计已落库'

$changeAudit = Invoke-Cardo GET '/api/security-audit/operations?category=change&limit=2'
Assert-Cardo ($changeAudit.items.Count -gt 0) 'operations 分类过滤可用'

Write-Host '==> 3. 生成网关拒绝日志并查询'
$code = curl.exe -s -m 3 -o NUL -w '%{http_code}' http://127.0.0.1:9080/phase5/audit
Assert-Cardo ($code -eq '401') '无令牌请求返回 401'

for ($i = 0; $i -lt 60; $i++) {
    curl.exe -s -m 3 -o NUL http://127.0.0.1:9080/phase5/audit
    curl.exe -s -m 3 -o NUL -H 'Authorization: Bearer invalid-phase5-token' http://127.0.0.1:9080/phase5/audit
    Start-Sleep -Milliseconds 30
}

Start-Sleep -Seconds 5
$logCount = [int](Invoke-ClickHouse 'SELECT count() FROM cardo.gateway_logs WHERE occurred_at >= now() - INTERVAL 1 HOUR')
Assert-Cardo ($logCount -gt 0) "ClickHouse 网关日志已写入（$logCount 条）"
$reasons = Invoke-ClickHouse 'SELECT reason FROM cardo.gateway_logs WHERE occurred_at >= now() - INTERVAL 1 HOUR GROUP BY reason'
Assert-Cardo ($reasons -match '(^|\s)missing_token(\s|$)') '日志包含 missing_token'
Assert-Cardo ($reasons -match '(^|\s)invalid_token(\s|$)') '日志包含 invalid_token'
Assert-Cardo ((Invoke-Psql 'cardo' "SELECT to_regclass('gateway.gateway_logs')") -eq '') '控制面 PostgreSQL 无网关日志表'

$encodedGateway = [uri]::EscapeDataString($deploymentName)
$gatewayLogs = Invoke-Cardo GET "/api/security-audit/gateway?gateway_id=$encodedGateway&limit=5"
Assert-Cardo ($gatewayLogs.source -eq 'gateway' -and $gatewayLogs.items.Count -gt 0) 'gateway Tab 返回日志'
Assert-Cardo ($gatewayLogs.coverage -eq 'sampled') 'gateway coverage=sampled'
Assert-Cardo ($gatewayLogs.retentionDays -eq 30) 'gateway retentionDays=30'
$firstLog = $gatewayLogs.items[0]
Assert-Cardo ($firstLog.details.sample_rate -ne $null) '日志带 sample_rate'
Assert-Cardo ($firstLog.details.window_count -ne $null) '日志带 window_count'

$export = Invoke-WebRequest -UseBasicParsing -Uri "$PanelBase/api/security-audit/operations/export?limit=5" `
    -WebSession $session -Headers @{ 'X-Requested-With' = 'cardo-console' }
Assert-Cardo ($export.StatusCode -eq 200 -and $export.Content.StartsWith('occurred_at')) 'CSV 导出可用'

Write-Host '==> 4. ClickHouse 降级'
& $podman stop cardo-clickhouse | Out-Null
Start-Sleep -Seconds 2
$degradedStatus = Get-CardoStatus '/api/security-audit/gateway?limit=1'
$degradedSources = Invoke-Cardo GET '/api/security-audit/sources'
$degradedGateway = $degradedSources.items | Where-Object { $_.source -eq 'gateway' }
$degradedOperations = Get-CardoStatus '/api/security-audit/operations?limit=1'
Assert-Cardo ($degradedStatus -eq 503) 'ClickHouse 停止时 gateway Tab 返回 503'
Assert-Cardo ($degradedGateway.available -eq $false) 'ClickHouse 停止时 source 标记不可用'
Assert-Cardo ($degradedOperations -eq 200) 'ClickHouse 停止时 operations 仍可用'
& $podman start cardo-clickhouse | Out-Null
for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep -Seconds 1
    try {
        if ((Invoke-ClickHouse 'SELECT 1') -eq '1') { break }
    }
    catch { }
}
Assert-Cardo ((Invoke-ClickHouse 'SELECT 1') -eq '1') 'ClickHouse 已恢复'

Write-Host '==> 5. 指标与 rollup'
$apisixMetrics = (Invoke-WebRequest -UseBasicParsing -Uri 'http://127.0.0.1:9091/apisix/prometheus/metrics').Content
Assert-Cardo ($apisixMetrics -match 'apisix_cardo_auth_requests_total') 'APISIX 指标包含 cardo-auth 请求计数'
$controlMetrics = (Invoke-WebRequest -UseBasicParsing -Uri "$PanelBase/metrics").Content
Assert-Cardo ($controlMetrics -match 'cardo_gateway_metric_scrapes_total') '控制面 /metrics 暴露采集指标'

Invoke-Cardo POST '/api/observability/gateways/collect' @{} | Out-Null
Invoke-Cardo POST '/api/observability/alerts/evaluate' @{} | Out-Null
Start-Sleep -Seconds 1
$overview = Invoke-Cardo GET '/api/observability/overview'
Assert-Cardo ($overview.counts.gateways -ge 1) '观测概览返回网关'
$managed = $overview.gateways | Where-Object { $_.deploymentId -eq $deploymentId }
Assert-Cardo ($managed.metricsRead -eq $true) '托管网关 metricsRead=true'
Assert-Cardo ($managed.logRead -eq $true) '网关 logRead=true'
$rollupCount = [int](Invoke-Psql 'cardo' "SELECT count(*) FROM gateway.metric_rollups WHERE deployment_id = '$deploymentId'")
Assert-Cardo ($rollupCount -gt 0) '指标 rollup 已写入'

$alerts = Invoke-Cardo GET '/api/observability/alerts?pageSize=20'
$denyAlert = $alerts.items | Where-Object { $_.kind -eq 'gateway_deny_rate' } | Select-Object -First 1
Assert-Cardo ($null -ne $denyAlert) '拒绝率告警已产生'
Assert-Cardo ($alerts.total -ge 1) '告警列表可查询'

Write-Host '==> 6. 告警恢复（把 rollup 移出窗口后评估）'
Invoke-Psql 'cardo' "UPDATE gateway.metric_rollups SET bucket_at = bucket_at - interval '1 hour' WHERE deployment_id = '$deploymentId'" | Out-Null
Invoke-Cardo POST '/api/observability/alerts/evaluate' @{} | Out-Null
Start-Sleep -Seconds 1
$resolved = (Invoke-Cardo GET '/api/observability/alerts?pageSize=20').items |
    Where-Object { $_.kind -eq 'gateway_deny_rate' -and $_.subjectId -eq $deploymentId } |
    Select-Object -First 1
Assert-Cardo ($resolved.state -eq 'resolved') '拒绝率告警已恢复'

Write-Host '==> 7. 自动漂移收敛'
$summary = (Invoke-Cardo GET "/api/gateway/deployments/$deploymentId").summary
$updated = Invoke-Cardo PUT "/api/gateway/deployments/$deploymentId" @{
    name = $summary.name
    adminUrl = $summary.adminUrl
    dataPlaneUrl = $summary.dataPlaneUrl
    sortOrder = $summary.sortOrder
    version = $summary.version
    autoReconcileEnabled = $true
    autoReconcileCooldownMinutes = 1
}
Assert-Cardo ($updated.autoReconcileEnabled -eq $true) '自动收敛已开启'

$route = (Invoke-Cardo GET "/api/gateway/deployments/$deploymentId/routes?pageSize=100").items |
    Where-Object { $_.name -eq 'phase5-audit-route' } | Select-Object -First 1
$routeId = $route.id
$started = (Get-Date).ToUniversalTime()
Invoke-Admin DELETE "/apisix/admin/routes/$routeId" | Out-Null
$missing = curl.exe -s -m 5 -o NUL -w '%{http_code}' -H "X-API-KEY: $($secrets['CARDO_ADMIN_KEY'])" `
    "$ApisixAdmin/apisix/admin/routes/$routeId"
Assert-Cardo ($missing -eq '404') 'APISIX 路由已删除以制造漂移'

$check = Invoke-Cardo POST "/api/gateway/deployments/$deploymentId/drift/check" @{}
Assert-Cardo ($check.hasDrift -eq $true) '漂移检查发现差异'

$converged = $false
for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep -Seconds 5
    $runs = (Invoke-Cardo GET "/api/gateway/deployments/$deploymentId/reconcile-runs?pageSize=5").items
    $run = $runs | Where-Object {
        ($_.status -eq 'converged') -and
        (([datetime]$_.startedAt).ToUniversalTime() -gt $started.AddSeconds(-5))
    } | Select-Object -First 1
    if ($run) { $converged = $true; break }
}
Assert-Cardo $converged '自动收敛在 150 秒内完成'

$restored = '000'
for ($i = 0; $i -lt 10; $i++) {
    $restored = curl.exe -s -m 5 -o NUL -w '%{http_code}' -H "X-API-KEY: $($secrets['CARDO_ADMIN_KEY'])" `
        "$ApisixAdmin/apisix/admin/routes/$routeId"
    if ($restored -eq '200') { break }
    Start-Sleep -Seconds 1
}
Assert-Cardo ($restored -eq '200') 'APISIX 路由已恢复'

$autoAudit = Invoke-Cardo GET '/api/security-audit/operations?action=gateway.deployment.auto_reconciled&limit=5'
Assert-Cardo ($autoAudit.items.Count -gt 0) '自动收敛审计已落库'
$final = (Invoke-Cardo GET "/api/gateway/deployments/$deploymentId").summary
Assert-Cardo ($null -ne $final.lastAutoReconcileAt) 'lastAutoReconcileAt 已写入'

Write-Host '==> 8. 内置角色'
$auditorPermissions = [int](Invoke-Psql 'cardo_idp' @'
SELECT count(*) FROM identity.roles r
JOIN identity.role_permissions p ON p.role_id = r.id
WHERE r.normalized_name = 'PLATFORM-AUDITOR' AND p.permission = 'audit.read'
'@)
Assert-Cardo ($auditorPermissions -eq 1) 'platform-auditor 角色拥有 audit.read'

Write-Host ''
Write-Host 'Phase 5 自动验收完成。'
Write-Host "  网关日志 $logCount 条（ClickHouse）"
Write-Host "  指标 rollup $rollupCount 条"
Write-Host "  告警 $($alerts.total) 条"
Write-Host '  自动收敛、降级、导出与内置角色已通过。'
