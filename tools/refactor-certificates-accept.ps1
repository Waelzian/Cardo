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
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("cardo-cert-accept-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null

function Assert-Cardo([bool]$Condition, [string]$Name, $Detail = $null) {
    if (-not $Condition) {
        $text = if ($Detail) { $Detail | ConvertTo-Json -Depth 10 -Compress } else { '' }
        throw "验收失败：$Name $text"
    }

    Write-Host "  [PASS] $Name"
}

function Invoke-Cardo {
    param([string]$Method, [string]$Path, $Body = $null)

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

function Invoke-CardoExpectError {
    param([string]$Method, [string]$Path, $Body = $null)

    try {
        Invoke-Cardo $Method $Path $Body | Out-Null
        throw "预期 $Method $Path 返回错误，但请求成功。"
    }
    catch {
        $response = $_.Exception.Response
        if ($null -eq $response) { throw }

        $reader = New-Object System.IO.StreamReader($response.GetResponseStream())
        $text = $reader.ReadToEnd()
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Body = $text }
    }
}

function Invoke-Admin {
    param([string]$BaseUrl, [string]$Method, [string]$Path, [string]$Key, $Body = $null)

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

    $response = Invoke-WebRequest -UseBasicParsing `
        -Uri "$PanelBase/auth/break-glass" `
        -Method Post `
        -ContentType 'application/json' `
        -Body (@{ password = $password } | ConvertTo-Json) `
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
    gateway.certificate_bindings,
    control.certificate_orders,
    control.certificates,
    control.certificate_issuers,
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
    $existing = $list.items | Where-Object { $_.name -eq '证书中心验收' } | Select-Object -First 1
    if ($existing) { return $existing }

    return Invoke-Cardo POST '/api/gateway/environments' @{
        name        = '证书中心验收'
        description = '证书中心与网关绑定自动验收环境'
        sortOrder   = 96
    }
}

function New-Gateway([string]$EnvironmentId, [string]$Name, [string]$AdminUrl, [string]$AdminKey, [string]$ViewerKey, [int]$SortOrder) {
    return Invoke-Cardo POST "/api/gateway/environments/$EnvironmentId/deployments" @{
        name                   = $Name
        adminUrl               = $AdminUrl
        dataPlaneUrl           = $AdminUrl -replace ':9181$', ':9081' -replace ':9180$', ':9080'
        adminKey               = $AdminKey
        viewerKey              = $ViewerKey
        sortOrder              = $SortOrder
        kind                   = 'managed'
        certificatePushEnabled = $true
        cardoAuthVersion       = '0.1'
    }
}

function Publish([string]$DeploymentId, [string]$Note) {
    $release = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/releases" @{ note = $Note }

    for ($i = 0; $i -lt 90; $i++) {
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

    throw '发布 90 秒内未收敛。'
}

function New-Material([string]$Name, [string]$CommonName) {
    $certPath = Join-Path $temp "$Name.crt"
    $keyPath = Join-Path $temp "$Name.key"
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & openssl req -x509 -newkey rsa:2048 -nodes -days 30 `
            -keyout $keyPath -out $certPath `
            -subj "/CN=$CommonName" `
            -addext "subjectAltName=DNS:$CommonName" 2>$null | Out-Null
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorAction
    }

    if ($exitCode -ne 0) {
        throw "openssl 生成证书失败：$Name"
    }

    return @{
        cert = (Get-Content -Raw $certPath).Trim()
        key  = (Get-Content -Raw $keyPath).Trim()
    }
}

function Wait-Binding([string]$CertificateId, [string]$BindingId, [string]$ExpectedStatus, [int]$ExpectedVersion = 0) {
    for ($i = 0; $i -lt 25; $i++) {
        $bindings = Invoke-Cardo GET "/api/certificates/$CertificateId/bindings"
        $binding = $bindings | Where-Object { $_.bindingId -eq $BindingId } | Select-Object -First 1

        if ($binding -and $binding.status -eq $ExpectedStatus `
                -and ($ExpectedVersion -eq 0 -or $binding.appliedMaterialVersion -eq $ExpectedVersion)) {
            return $binding
        }

        Start-Sleep -Seconds 2
    }

    throw "绑定 $BindingId 未在 50 秒内达到 $ExpectedStatus（期望版本 $ExpectedVersion）。"
}

function Get-AdminSsls([string]$BaseUrl, [string]$Key) {
    $response = Invoke-Admin $BaseUrl GET '/apisix/admin/ssls?page_size=100' $Key
    return @($response.list | ForEach-Object { $_.value })
}

function Get-Ssl([string]$BaseUrl, [string]$Key, [string]$Id) {
    return (Get-AdminSsls $BaseUrl $Key) | Where-Object { $_.id -eq $Id } | Select-Object -First 1
}

Write-Host '==> 证书中心与网关绑定验收'
if ($Reset) { Reset-GatewayData }

Connect-BreakGlass

$environment = Ensure-Environment
$managedA = New-Gateway $environment.id '证书验收 A' $ApisixAdminA $secrets['CARDO_ADMIN_KEY'] $secrets['CARDO_VIEWER_KEY'] 10
$managedB = New-Gateway $environment.id '证书验收 B' $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B'] $secrets['CARDO_VIEWER_KEY_B'] 20

Write-Host '=== 1. 手工证书绑定到两个网关 ==='
$material = New-Material 'server-v1' 'phase6.example.test'
$serverCert = Invoke-Cardo POST '/api/certificates' @{
    name         = 'phase6-server'
    source       = 'manual'
    pairs        = @($material)
    autoRenew    = $false
    acmeDomains  = @()
}
Assert-Cardo ($serverCert.materialVersion -eq 1) '证书创建后材料版本为 1'

$bindingA = Invoke-Cardo POST "/api/gateway/deployments/$($managedA.id)/certificate-bindings" @{
    certificateId = $serverCert.id
    name          = 'phase6-server'
    usage         = 'server'
    snis          = @('phase6.example.test')
    sslProtocols  = @('TLSv1.2', 'TLSv1.3')
}
$bindingB = Invoke-Cardo POST "/api/gateway/deployments/$($managedB.id)/certificate-bindings" @{
    certificateId = $serverCert.id
    name          = 'phase6-server'
    usage         = 'server'
    snis          = @('phase6.example.test')
    sslProtocols  = @('TLSv1.2', 'TLSv1.3')
}

Assert-Cardo ($bindingA.id -ne $bindingB.id) '两个网关得到不同绑定 ID'
Assert-Cardo ($bindingA.certificateId -eq $serverCert.id -and $bindingB.certificateId -eq $serverCert.id) '绑定引用同一平台证书'

Publish $managedA.id '证书验收发布 A' | Out-Null
Publish $managedB.id '证书验收发布 B' | Out-Null
Wait-Binding $serverCert.id $bindingA.id 'applied' 1 | Out-Null
Wait-Binding $serverCert.id $bindingB.id 'applied' 1 | Out-Null
Assert-Cardo $true '手工发布收敛后绑定回写 applied / 版本 1'

$sslA = Get-Ssl $ApisixAdminA $secrets['CARDO_ADMIN_KEY'] $bindingA.id
$sslB = Get-Ssl $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B'] $bindingB.id
Assert-Cardo ($null -ne $sslA -and $null -ne $sslB) '两端数据面生成 binding ID 对应的 SSL 对象'
Assert-Cardo ($sslA.snis -contains 'phase6.example.test' -and $sslB.snis -contains 'phase6.example.test') '两端 SSL 对象包含 SNI'

Write-Host '=== 2. 更新材料后按网关分别发布 ==='
$materialV2 = New-Material 'server-v2' 'phase6-v2.example.test'
$serverCertDetail = Invoke-Cardo GET "/api/certificates/$($serverCert.id)"
$updated = Invoke-Cardo PUT "/api/certificates/$($serverCert.id)" @{
    certificate = @{
        name        = 'phase6-server'
        source      = 'manual'
        pairs       = @($materialV2)
        autoRenew   = $false
        acmeDomains = @()
    }
    version = $serverCertDetail.version
}
Assert-Cardo ($updated.materialVersion -eq 2) '材料更新后版本递增为 2'

$bindings = Invoke-Cardo GET "/api/certificates/$($serverCert.id)/bindings"
Assert-Cardo (($bindings | Where-Object { $_.status -eq 'pending' }).Count -eq 2) '材料更新后两个绑定都标记为待发布'

Publish $managedA.id '证书验收发布 A（新材料）' | Out-Null
Wait-Binding $serverCert.id $bindingA.id 'applied' 2 | Out-Null
$bindingBPending = Wait-Binding $serverCert.id $bindingB.id 'pending'
Assert-Cardo ($bindingBPending.appliedMaterialVersion -eq 1) 'A 已应用版本 2，B 仍停留在版本 1'
$sslAV2 = Get-Ssl $ApisixAdminA $secrets['CARDO_ADMIN_KEY'] $bindingA.id
$sslBV1 = Get-Ssl $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B'] $bindingB.id
Assert-Cardo ($sslAV2.cert -ne $sslB.cert) '只发布 A 时 A 使用新材料、B 保持旧材料'
Assert-Cardo ($sslBV1.cert -eq $sslB.cert) '未发布 B 时 B 的 SSL 未变化'

Publish $managedB.id '证书验收发布 B（新材料）' | Out-Null
$sslBV2 = Get-Ssl $ApisixAdminB $secrets['CARDO_ADMIN_KEY_B'] $bindingB.id
Assert-Cardo ($sslBV2.cert -eq $sslAV2.cert) '发布 B 后两端材料一致'

Write-Host '=== 3. 客户端绑定与上游引用保护 ==='
$clientMaterial = New-Material 'client-v1' 'phase6-client.example.test'
$clientCert = Invoke-Cardo POST '/api/certificates' @{
    name        = 'phase6-client'
    source      = 'manual'
    pairs       = @($clientMaterial)
    autoRenew   = $false
    acmeDomains = @()
}
$clientBinding = Invoke-Cardo POST "/api/gateway/deployments/$($managedA.id)/certificate-bindings" @{
    certificateId = $clientCert.id
    name          = 'phase6-client'
    usage         = 'client'
    snis          = @()
    sslProtocols  = @()
}

$upstream = Invoke-Cardo POST "/api/gateway/deployments/$($managedA.id)/clusters" @{
    name                 = 'phase6-upstream'
    scheme               = 'https'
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
    tlsVerify = $true
    tlsClientCertBindingId = $clientBinding.id
    tlsCaCerts = $null
}
Invoke-Cardo POST "/api/gateway/clusters/$($upstream.id)/destinations" @{
    host = 'upstream-a'; port = 8080; weight = 1; enabled = $true
} | Out-Null

$blocked = Invoke-CardoExpectError DELETE "/api/gateway/certificate-bindings/$($clientBinding.id)"
Assert-Cardo ($blocked.Status -eq 409) '上游引用 client 绑定时删除返回 409'

$upstreamDetail = Invoke-Cardo GET "/api/gateway/clusters/$($upstream.id)"
Invoke-Cardo PUT "/api/gateway/clusters/$($upstream.id)" @{
    cluster = @{
        name = 'phase6-upstream'; description = $null; scheme = 'https'; lbType = 'roundrobin'
        hashOn = $null; hashKey = $null; passHost = 'node'; upstreamHost = $null
        connectTimeout = 6; sendTimeout = 60; readTimeout = 60; retries = 1; retryTimeout = $null
        healthCheckEnabled = $false; healthCheckType = $null; healthCheckPath = '/'
        healthCheckInterval = 5; healthCheckTimeout = 3; healthCheckHealthy = 2; healthCheckUnhealthy = 3
        passiveHealthCheckEnabled = $false; passiveHealthyHttpStatuses = @(200,201,204)
        passiveUnhealthyHttpStatuses = @(500,502,503,504); passiveHealthySuccesses = 5
        passiveUnhealthyHttpFailures = 5; passiveUnhealthyTcpFailures = 5; passiveUnhealthyTimeouts = 5
        keepalivePoolSize = 64; keepalivePoolIdleTimeout = 60; keepalivePoolRequests = 1000
        warmUpEnabled = $false; warmUpSeconds = 60; warmUpMinWeightPercent = 10
        tlsVerify = $true; tlsClientCertBindingId = $null; tlsCaCerts = $null
    }
    version = $upstreamDetail.version
} | Out-Null
Invoke-Cardo DELETE "/api/gateway/certificate-bindings/$($clientBinding.id)" | Out-Null
Assert-Cardo $true '解除上游引用后 client 绑定可删除'

Write-Host '=== 4. 证书有绑定时禁止删除 ==='
$inUse = Invoke-CardoExpectError DELETE "/api/certificates/$($serverCert.id)"
Assert-Cardo ($inUse.Status -eq 409) '有网关绑定时删除证书返回 409'

Invoke-Cardo DELETE "/api/gateway/certificate-bindings/$($bindingA.id)" | Out-Null
Invoke-Cardo DELETE "/api/gateway/certificate-bindings/$($bindingB.id)" | Out-Null
Invoke-Cardo DELETE "/api/certificates/$($serverCert.id)" | Out-Null
Assert-Cardo $true '解除全部绑定后可删除证书'

Write-Host '=== 5. ACME 证书绑定推送开关 ==='
$issuer = Invoke-Cardo POST '/api/control/certificate-issuers' @{
    name = 'phase6-issuer'; provider = 'cloudflare'; acmeDirectory = 'letsencrypt-staging'
    accountEmail = 'phase6@example.test'; renewalLeadDays = 30; enabled = $true
    providerCredentials = @{ apiToken = 'phase6-fake-token' }
}
$acmeCert = Invoke-Cardo POST '/api/certificates' @{
    name        = 'phase6-acme'
    source      = 'acme'
    pairs       = $null
    autoRenew   = $false
    acmeIssuerId = $issuer.id
    acmeDomains = @('phase6-acme.example.test')
}
# 健康探测会持续更新部署行；注册信息更新需要重取 version 后重试。
$pushUpdated = $false
for ($i = 0; $i -lt 12; $i++) {
    $registry = Invoke-Cardo GET "/api/gateway/registry/$($managedB.id)"
    try {
        Invoke-Cardo PUT "/api/gateway/deployments/$($managedB.id)/registry" @{
            kind = 'managed'
            certificatePushEnabled = $false
            cardoAuthVersion = '0.1'
            version = $registry.version
        } | Out-Null
        $pushUpdated = $true
        break
    }
    catch {
        $status = [int]$_.Exception.Response.StatusCode
        if ($status -ne 409) { throw }
        Start-Sleep -Seconds 1
    }
}

if (-not $pushUpdated) {
    throw '关闭证书推送失败：注册信息版本持续冲突。'
}

$pushOff = Invoke-CardoExpectError POST "/api/gateway/deployments/$($managedB.id)/certificate-bindings" @{
    certificateId = $acmeCert.id; name = 'phase6-acme'; usage = 'server'
    snis = @('phase6-acme.example.test'); sslProtocols = @()
}
Assert-Cardo ($pushOff.Status -eq 409) '推送关闭的网关不能绑定 ACME 证书'

Write-Host '=== 6. ACME 签发与系统推送 ==='
$pebbleIssuer = Invoke-Cardo POST '/api/control/certificate-issuers' @{
    name = 'phase6-pebble'; provider = 'cloudflare'
    acmeDirectory = 'https://127.0.0.1:14000/dir'
    accountEmail = 'phase6@example.test'; renewalLeadDays = 30; enabled = $true
    providerCredentials = @{
        apiToken = 'mock'
        endpoint = 'http://localhost:8080/client/v4'
        skipPropagation = $true
    }
}
$acmeIssued = Invoke-Cardo POST '/api/certificates' @{
    name         = 'phase6-pebble-cert'
    source       = 'acme'
    pairs        = $null
    autoRenew    = $false
    acmeIssuerId = $pebbleIssuer.id
    acmeDomains  = @('example.test')
}
$acmeBinding = Invoke-Cardo POST "/api/gateway/deployments/$($managedA.id)/certificate-bindings" @{
    certificateId = $acmeIssued.id
    name          = 'phase6-pebble'
    usage         = 'server'
    snis          = @('example.test')
    sslProtocols  = @()
}

$issued = $null
for ($i = 0; $i -lt 90; $i++) {
    $issued = Invoke-Cardo GET "/api/certificates/$($acmeIssued.id)"
    if ($issued.status -in @('issued', 'expiring', 'failed')) { break }
    Start-Sleep -Seconds 2
}

Assert-Cardo ($issued.status -in @('issued', 'expiring')) "ACME 证书签发成功（$($issued.status)）" $issued

Wait-Binding $acmeIssued.id $acmeBinding.id 'applied' 1 | Out-Null
$sslAcme = Get-Ssl $ApisixAdminA $secrets['CARDO_ADMIN_KEY'] $acmeBinding.id
Assert-Cardo ($null -ne $sslAcme) 'ACME 签发后系统发布把 SSL 下发到网关 A'

Write-Host '==> 证书中心验收通过'
Remove-Item -Recurse -Force $temp
