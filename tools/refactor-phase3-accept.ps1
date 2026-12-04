param(
    [string]$PanelBase = 'http://localhost:5080',
    [string]$ApisixAdminA = 'http://127.0.0.1:9180',
    [string]$ApisixAdminB = 'http://127.0.0.1:9181',
    [switch]$Reset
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

    Invoke-RestMethod @params
}

function Invoke-CardoExpectError {
    param(
        [string]$Method,
        [string]$Path,
        $Body = $null
    )

    try {
        Invoke-Cardo $Method $Path $Body | Out-Null
        throw "预期 $Method $Path 返回错误，但请求成功。"
    }
    catch {
        $response = $_.Exception.Response
        if ($null -eq $response) {
            throw
        }

        $reader = New-Object System.IO.StreamReader($response.GetResponseStream())
        $text = $reader.ReadToEnd()
        return [pscustomobject]@{
            Status = [int]$response.StatusCode
            Body   = $text
        }
    }
}

function Invoke-Admin {
    param(
        [string]$BaseUrl,
        [string]$Method,
        [string]$Path,
        [string]$Key,
        $Body = $null
    )

    $params = @{
        Uri     = "$BaseUrl$Path"
        Method  = $Method
        Headers = @{ 'X-API-KEY' = $Key }
    }

    if ($null -ne $Body) {
        $params.ContentType = 'application/json'
        $params.Body = [System.Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 20 -Compress))
    }

    Invoke-RestMethod @params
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

    $match = [regex]::Match([string]$response.Headers['Set-Cookie'], 'cardo\.panel=([^;]+)')
    if (-not $match.Success) {
        throw 'break-glass 登录没有返回 cardo.panel Cookie。'
    }

    $cookie = New-Object System.Net.Cookie('cardo.panel', $match.Groups[1].Value, '/', ([Uri]$PanelBase).Host)
    $cookie.Secure = $false
    $session.Cookies.Add($cookie)
    Write-Host '  已使用 break-glass 建立面板会话。'
}

function Reset-GatewayData {
    Write-Host '==> 清空 gateway/control 数据与 APISIX etcd（-Reset）'
    $truncate = @'
TRUNCATE TABLE
    gateway.route_policies,
    gateway.global_plugins,
    gateway.plugin_metadata,
    gateway.plugin_secrets,
    gateway.consumer_credentials,
    gateway.route_consumer_bindings,
    gateway.consumers,
    gateway.consumer_groups,
    gateway.destinations,
    gateway.routes,
    gateway.upstream_clusters,
    gateway.certificates,
    gateway.certificate_orders,
    gateway.certificate_alert_states,
    gateway.snapshot_secrets,
    gateway.snapshot_resources,
    gateway.release_steps,
    gateway.releases,
    gateway.config_snapshots,
    gateway.observed_resources,
    gateway.drift_reports,
    gateway.reconcile_runs,
    gateway.plugin_catalog,
    gateway.cluster_leases,
    gateway.applications,
    control.deployment_credentials,
    control.gateway_deployments,
    control.environments
CASCADE;
'@

    & $podman exec cardo-postgres psql -U cardo -d cardo -v ON_ERROR_STOP=1 -c $truncate | Out-Null
    $etcdUser = "root:$($secrets['CARDO_ETCD_ROOT_PASSWORD'])"
    & $podman exec cardo-etcd etcdctl --user $etcdUser del --prefix /apisix | Out-Null
    & $podman exec cardo-etcd-b etcdctl --user $etcdUser del --prefix /apisix | Out-Null
    & $podman restart cardo-apisix cardo-apisix-b | Out-Null

    foreach ($pair in @(
            @{ Url = $ApisixAdminA; Key = $secrets['CARDO_ADMIN_KEY'] },
            @{ Url = $ApisixAdminB; Key = $secrets['CARDO_ADMIN_KEY_B'] }
        )) {
        for ($i = 0; $i -lt 60; $i++) {
            try {
                Invoke-Admin $pair.Url GET '/apisix/admin/routes?page_size=1' $pair.Key | Out-Null
                break
            }
            catch {
                if ($i -eq 59) { throw }
                Start-Sleep -Seconds 1
            }
        }
    }
}

function Ensure-Environment {
    $list = Invoke-Cardo GET '/api/gateway/environments?pageSize=100'
    $existing = $list.items | Where-Object { $_.name -eq 'Phase 3 验收' } | Select-Object -First 1
    if ($existing) {
        return $existing
    }

    return Invoke-Cardo POST '/api/gateway/environments' @{
        name        = 'Phase 3 验收'
        description = 'Gateway Registry 自动验收环境'
        sortOrder   = 95
    }
}

function New-Gateway {
    param(
        [string]$EnvironmentId,
        [string]$Name,
        [string]$AdminUrl,
        [string]$DataPlaneUrl,
        [string]$AdminKey,
        [string]$ViewerKey,
        [string]$Kind,
        [bool]$CertificatePush,
        [int]$SortOrder
    )

    return Invoke-Cardo POST "/api/gateway/environments/$EnvironmentId/deployments" @{
        name                   = $Name
        adminUrl               = $AdminUrl
        dataPlaneUrl           = $DataPlaneUrl
        adminKey               = $AdminKey
        viewerKey              = $ViewerKey
        sortOrder              = $SortOrder
        kind                   = $Kind
        certificatePushEnabled = $CertificatePush
        cardoAuthVersion       = '0.1'
    }
}

function Get-RegistryEntry([string]$Id) {
    return Invoke-Cardo GET "/api/gateway/registry/$Id"
}

function Set-RegistryKind([string]$Id, [string]$Kind, [bool]$CertificatePush) {
    $entry = Get-RegistryEntry $Id
    return Invoke-Cardo PUT "/api/gateway/deployments/$Id/registry" @{
        kind                   = $Kind
        certificatePushEnabled = $CertificatePush
        cardoAuthVersion       = '0.1'
        version                = $entry.version
    }
}

function Ensure-Application([string]$DeploymentId) {
    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/applications?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'phase3-app' } | Select-Object -First 1
    if ($existing) {
        return $existing
    }

    return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/applications" @{
        name               = 'phase3-app'
        description        = 'Gateway Registry 验收应用'
        resourceIdentifier = $null
        enabled            = $true
    }
}

function Ensure-Cluster([string]$DeploymentId) {
    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/clusters?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq 'phase3-upstream' } | Select-Object -First 1

    if (-not $existing) {
        $existing = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/clusters" @{
            name                 = 'phase3-upstream'
            description          = 'Gateway Registry 验收上游'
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

function Ensure-Route([string]$DeploymentId, [string]$ApplicationId, [string]$ClusterId, [string]$Name, [string]$Path) {
    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/routes?pageSize=100"
    $existing = $list.items | Where-Object { $_.name -eq $Name } | Select-Object -First 1

    $payload = @{
        kind              = 'http'
        applicationId     = $ApplicationId
        name              = $Name
        description       = 'Gateway Registry 验收路由'
        hosts             = @()
        paths             = @(@{ value = $Path; type = 'prefix' })
        vars              = @()
        remoteAddrs       = @()
        methods           = @()
        methodScopes      = $null
        priority          = 10
        enableWebsocket   = $false
        protection        = 'anonymous'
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

    if ($existing) {
        return $existing
    }

    return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/routes" $payload
}

function Publish([string]$DeploymentId, [string]$Note) {
    $release = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/releases" @{ note = $Note }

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

    throw '发布 60 秒内未收敛。'
}

function Get-AdminRoutes([string]$BaseUrl, [string]$Key) {
    $response = Invoke-Admin $BaseUrl GET '/apisix/admin/routes?page_size=100' $Key
    return @($response.list | ForEach-Object { $_.value })
}

function Remove-AdminRoute([string]$BaseUrl, [string]$Key, [string]$RouteId) {
    Invoke-Admin $BaseUrl DELETE "/apisix/admin/routes/$RouteId" $Key | Out-Null
}

Write-Host '==> Phase 3 Gateway Registry 验收'
if ($Reset) {
    Reset-GatewayData
}

Write-Host '==> 1. 登录并准备环境'
Connect-BreakGlass
$environment = Ensure-Environment
Write-Host "  环境 $($environment.name)"

Write-Host '==> 2. 注册托管网关 A 与外部网关 B'
$managed = New-Gateway $environment.id 'Phase3 托管网关' $ApisixAdminA 'http://127.0.0.1:9080' `
    $secrets['CARDO_ADMIN_KEY'] $secrets['CARDO_VIEWER_KEY'] 'managed' $true 1
$external = New-Gateway $environment.id 'Phase3 外部网关' $ApisixAdminB 'http://127.0.0.1:9081' `
    $secrets['CARDO_ADMIN_KEY_B'] $secrets['CARDO_VIEWER_KEY_B'] 'external' $false 2
Write-Host "  托管 $($managed.id) / 外部 $($external.id)"

$managedProbe = Invoke-Cardo POST "/api/gateway/deployments/$($managed.id)/probe"
$externalProbe = Invoke-Cardo POST "/api/gateway/deployments/$($external.id)/probe"
Assert-Cardo ($managedProbe.healthStatus -eq 'healthy') '托管网关探测健康'
Assert-Cardo ($externalProbe.healthStatus -eq 'healthy') '外部网关探测健康'
Assert-Cardo ($managedProbe.cardoAuthPresent -eq $true) '托管网关已装载 cardo-auth'
Assert-Cardo ($externalProbe.cardoAuthPresent -eq $true) '外部网关已装载 cardo-auth'

Invoke-Cardo PUT "/api/gateway/deployments/$($managed.id)/plugin-installations/settings" @{ enabled = $true } | Out-Null

$managedEntry = Get-RegistryEntry $managed.id
$externalEntry = Get-RegistryEntry $external.id
Assert-Cardo ($managedEntry.capabilities.reconcile -eq $true) '托管网关允许漂移收敛'
Assert-Cardo ($managedEntry.capabilities.pluginInstall -eq $true) '托管网关允许插件安装'
Assert-Cardo ($externalEntry.capabilities.reconcile -eq $false) '外部网关禁止漂移收敛'
Assert-Cardo ($externalEntry.capabilities.pluginInstall -eq $false) '外部网关禁止插件安装'
Assert-Cardo ($externalEntry.capabilities.agentEnroll -eq $false) '外部网关禁止代理入网'
Assert-Cardo ($externalEntry.capabilities.deregisterMode -eq 'registry_only') '外部网关注销仅移除注册'

$registry = Invoke-Cardo GET "/api/gateway/registry?environmentId=$($environment.id)&pageSize=100"
Assert-Cardo ($registry.total -eq 2) '注册表返回两台网关'
$summary = Invoke-Cardo GET '/api/gateway/registry/summary'
Assert-Cardo ($summary.managed -ge 1 -and $summary.external -ge 1) '注册表摘要包含托管与外部'

Write-Host '==> 3. 两台网关分别发布并读回'
$managedApp = Ensure-Application $managed.id
$managedCluster = Ensure-Cluster $managed.id
$managedRoute = Ensure-Route $managed.id $managedApp.id $managedCluster.id 'phase3-managed' '/phase3/managed'
Publish $managed.id 'Phase 3 managed acceptance' | Out-Null
$managedLive = (Get-AdminRoutes $ApisixAdminA $secrets['CARDO_ADMIN_KEY']) |
    Where-Object { $_.id -eq $managedRoute.id }
Assert-Cardo ($null -ne $managedLive) '托管网关发布后读回路由'

$externalApp = Ensure-Application $external.id
$externalCluster = Ensure-Cluster $external.id
$externalRoute = Ensure-Route $external.id $externalApp.id $externalCluster.id 'phase3-external' '/phase3/external'
Publish $external.id 'Phase 3 external acceptance' | Out-Null
$externalLive = (Get-AdminRoutes $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B']) |
    Where-Object { $_.id -eq $externalRoute.id }
Assert-Cardo ($null -ne $externalLive) '外部网关发布后读回路由'

Write-Host '==> 4. 托管网关漂移：检测并人工收敛'
Remove-AdminRoute $ApisixAdminA $secrets['CARDO_ADMIN_KEY'] $managedRoute.id
$managedCheck = Invoke-Cardo POST "/api/gateway/deployments/$($managed.id)/drift/check"
Assert-Cardo ($managedCheck.ok -eq $true -and $managedCheck.hasDrift -eq $true) '托管网关检测到漂移'
$run = Invoke-Cardo POST "/api/gateway/deployments/$($managed.id)/reconcile" @{}
Assert-Cardo ($run.status -eq 'converged') '托管网关人工收敛成功'
$managedRestored = (Get-AdminRoutes $ApisixAdminA $secrets['CARDO_ADMIN_KEY']) |
    Where-Object { $_.id -eq $managedRoute.id }
Assert-Cardo ($null -ne $managedRestored) '托管网关收敛后路由恢复'

Write-Host '==> 5. 外部网关漂移：只报告，拒绝收敛'
Remove-AdminRoute $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B'] $externalRoute.id
$externalCheck = Invoke-Cardo POST "/api/gateway/deployments/$($external.id)/drift/check"
Assert-Cardo ($externalCheck.ok -eq $true -and $externalCheck.hasDrift -eq $true) '外部网关检测到漂移'
$denied = Invoke-CardoExpectError POST "/api/gateway/deployments/$($external.id)/reconcile" @{}
Assert-Cardo ($denied.Status -eq 409) '外部网关收敛返回 409'
Assert-Cardo ($denied.Body -match 'capability_not_supported') '外部网关收敛错误码正确'
$stillMissing = (Get-AdminRoutes $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B']) |
    Where-Object { $_.id -eq $externalRoute.id }
Assert-Cardo ($null -eq $stillMissing) '外部网关漂移后不自动修复'

$pluginDenied = Invoke-CardoExpectError PUT "/api/gateway/deployments/$($external.id)/plugin-installations/settings" @{ enabled = $true }
Assert-Cardo ($pluginDenied.Status -eq 409 -and $pluginDenied.Body -match 'capability_not_supported') '外部网关插件安装设置被拒绝'
$agentDenied = Invoke-CardoExpectError POST "/api/gateway/deployments/$($external.id)/agents/enrollment-tokens"
Assert-Cardo ($agentDenied.Status -eq 409 -and $agentDenied.Body -match 'capability_not_supported') '外部网关代理入网被拒绝'

Write-Host '==> 6. 类型切换：外部 → 托管 → 外部'
$switched = Set-RegistryKind $external.id 'managed' $true
Assert-Cardo ($switched.capabilities.reconcile -eq $true) '外部切换托管后允许收敛'
$fixed = Invoke-Cardo POST "/api/gateway/deployments/$($external.id)/reconcile" @{}
Assert-Cardo ($fixed.status -eq 'converged') '切换托管后收敛恢复外部网关路由'
$restored = (Get-AdminRoutes $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B']) |
    Where-Object { $_.id -eq $externalRoute.id }
Assert-Cardo ($null -ne $restored) '切换托管后外部网关路由恢复'
$reverted = Set-RegistryKind $external.id 'external' $false
Assert-Cardo ($reverted.capabilities.reconcile -eq $false) '切回外部后禁止收敛'

Write-Host '==> 7. 注销语义'
Invoke-Cardo POST "/api/gateway/deployments/$($external.id)/offline" | Out-Null
$externalGone = Invoke-CardoExpectError GET "/api/gateway/registry/$($external.id)"
Assert-Cardo ($externalGone.Status -eq 404) '外部网关注销后注册表不可见'
$externalKept = (Get-AdminRoutes $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B']) |
    Where-Object { $_.id -eq $externalRoute.id }
Assert-Cardo ($null -ne $externalKept) '外部网关注销保留数据面路由'

Invoke-Cardo POST "/api/gateway/deployments/$($managed.id)/offline" | Out-Null
$managedGone = Invoke-CardoExpectError GET "/api/gateway/registry/$($managed.id)"
Assert-Cardo ($managedGone.Status -eq 404) '托管网关注销后注册表不可见'
$managedPurged = (Get-AdminRoutes $ApisixAdminA $secrets['CARDO_ADMIN_KEY']) |
    Where-Object { $_.id -eq $managedRoute.id }
Assert-Cardo ($null -eq $managedPurged) '托管网关注销清理数据面路由'

Write-Host ''
Write-Host 'Phase 3 Gateway Registry 验收通过。'
