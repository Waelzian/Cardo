param(
    [string]$BaseUrl = 'http://127.0.0.1:5080',
    [string]$UserName = 'admin',
    [string]$Password = '',
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

if ([string]::IsNullOrWhiteSpace($Password)) {
    $Password = $env:CARDO_DEMO_PASSWORD
}

if ([string]::IsNullOrWhiteSpace($Password)) {
    throw '请通过 -Password 或环境变量 CARDO_DEMO_PASSWORD 提供演示管理员口令；脚本不再内置默认口令。'
}

if (-not $Force) {
    Write-Host '这会清空 gateway-a / gateway-b 的全部网关数据（环境、部署、路由、上游、调用方、密钥、证书、发布记录）。'
    $answer = Read-Host '输入 RESET 继续'
    if ($answer -ne 'RESET') {
        throw '已取消。'
    }
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$shellExe = (Get-Process -Id $PID).Path
$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

. (Join-Path $PSScriptRoot 'lib\DevSecrets.ps1')
$secrets = Initialize-CardoDevSecrets -RepoRoot $repoRoot
$adminKey = $secrets['CARDO_ADMIN_KEY']
$adminKeyB = $secrets['CARDO_ADMIN_KEY_B']
$viewerKey = $secrets['CARDO_VIEWER_KEY']
$viewerKeyB = $secrets['CARDO_VIEWER_KEY_B']
$dbConnection = Get-CardoConnectionString -Secrets $secrets -Database 'cardo'
# 种子工具要与 Host 使用同一份证书保护的密钥环。
$env:DataProtection__CertificatePath = $secrets['CARDO_DP_CERT_PATH']
$env:DataProtection__CertificatePassword = $secrets['CARDO_DP_CERT_PASSWORD']

$hostHealth = & curl.exe -s -m 2 -o NUL -w '%{http_code}' 'http://127.0.0.1:5080/health' 2>$null
if ($hostHealth -ne '200') {
    throw '控制面板未运行。请先执行 tools/dev-start.ps1，再运行本脚本。'
}

$edgeHealth = & curl.exe -s -m 2 -o NUL -w '%{http_code}' 'http://127.0.0.1:5082/health' 2>$null
if ($edgeHealth -ne '200') {
    Write-Host 'IdentityEdge 未就绪，启动容器 ...'
    & $shellExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'edge-up.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw 'IdentityEdge 启动失败。'
    }
}

function Invoke-Cardo {
    param([string]$Method, [string]$Path, $Body)

    $params = @{
        Uri         = "$BaseUrl$Path"
        Method      = $Method
        WebSession  = $session
        Headers     = @{ 'X-Requested-With' = 'cardo-console' }
        ContentType = 'application/json; charset=utf-8'
    }

    if ($null -ne $Body) {
        $json = $Body | ConvertTo-Json -Depth 30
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

function Wait-Apisix {
    param([string]$AdminUrl, [string]$AdminKey, [string]$Name)

    for ($i = 0; $i -lt 90; $i++) {
        $status = & curl.exe -s -m 2 -o NUL -w '%{http_code}' -H "X-API-KEY: $AdminKey" "$AdminUrl/apisix/admin/routes" 2>$null
        if ($LASTEXITCODE -eq 0 -and $status -eq '200') {
            Write-Host "  $Name 已就绪"
            return
        }

        Start-Sleep -Seconds 1
    }

    throw "$Name Admin API 启动超时。"
}

function Wait-Release {
    param([string]$DeploymentId, [string]$ReleaseId, [int]$TimeoutSeconds = 180)

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $detail = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/releases/$ReleaseId"
        $status = $detail.summary.status
        if ($status -in @('converged', 'rolled_back', 'blocked', 'inconsistent')) {
            Write-Host "  发布 $ReleaseId -> $status"
            return $detail
        }

        Start-Sleep -Seconds 1
    }

    throw '发布超时。'
}

function Publish-Deployment {
    param([string]$DeploymentId, [string]$Note)

    $precheck = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/releases/precheck"
    if (-not $precheck.canPublish) {
        $issues = ($precheck.blocking | ForEach-Object { "$($_.resourceType)/$($_.resourceName): $($_.message)" }) -join '; '
        throw "发布前检查未通过：$issues"
    }

    $release = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/releases" @{ note = $Note }
    Write-Host "  已提交发布 v$($release.version)"
    $result = Wait-Release -DeploymentId $DeploymentId -ReleaseId $release.id

    if ($result.summary.status -eq 'inconsistent') {
        Write-Warning '发布状态为 inconsistent；所有步骤可能已成功，尝试 reconcile 收敛 ...'
        Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/reconcile" @{} | Out-Null
        Start-Sleep -Seconds 2
        $result = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/releases/$($release.id)"

        if ($result.summary.status -ne 'converged') {
            throw "发布未收敛：$($result.summary.status) $($result.summary.failureSummary)"
        }

        Write-Host '  reconcile 后已收敛'
    }

    if ($result.summary.status -ne 'converged') {
        throw "发布未收敛：$($result.summary.status) $($result.summary.failureSummary)"
    }

    return $result
}

Write-Host '=== 1. 登录 ==='
. (Join-Path $PSScriptRoot 'lib\DevSession.ps1')
Connect-CardoSession -Session $session -BaseUrl $BaseUrl -UserName $UserName -Password $Password | Out-Null
Write-Host '  登录成功'

Write-Host '=== 2. 清空 gateway-a / gateway-b 数据 ==='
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

# 全新库里没有业务资源；应用绑定与 bearer 演示依赖这两个资源与 scope。
$seedResources = @'
INSERT INTO oidc.resources
    (id, identifier, display_name, description, enabled,
     include_email_claim, include_groups_claim, created_at, updated_at)
VALUES
    (gen_random_uuid(), 'urn:cardo:resource:orders', 'Orders', 'Demo resource for order APIs', true, false, false, now(), now()),
    (gen_random_uuid(), 'urn:cardo:resource:billing', 'Billing', 'Demo resource for billing APIs', true, false, false, now(), now())
ON CONFLICT (identifier) DO NOTHING;

INSERT INTO oidc.scopes
    (id, name, resource_id, display_name, is_builtin, created_at, updated_at)
SELECT gen_random_uuid(), v.name, r.id, v.display_name, false, now(), now()
FROM (VALUES
        ('orders.read', 'Read orders', 'urn:cardo:resource:orders'),
        ('orders.write', 'Write orders', 'urn:cardo:resource:orders'),
        ('billing.read', 'Read billing', 'urn:cardo:resource:billing')
     ) AS v(name, display_name, identifier)
JOIN oidc.resources r ON r.identifier = v.identifier
ON CONFLICT (name) DO NOTHING;
'@

& $podman exec cardo-postgres psql -U cardo -d cardo -v ON_ERROR_STOP=1 -c $seedResources | Out-Null
Write-Host '  管理库已清空（业务资源已补齐）'

& $podman exec cardo-etcd etcdctl del --prefix /apisix | Out-Null
& $podman exec cardo-etcd-b etcdctl del --prefix /apisix | Out-Null
Write-Host '  APISIX etcd 已清空'

& $podman restart cardo-apisix cardo-apisix-b | Out-Null
Wait-Apisix -AdminUrl 'http://127.0.0.1:9180' -AdminKey $adminKey -Name 'gateway-a'
Wait-Apisix -AdminUrl 'http://127.0.0.1:9181' -AdminKey $adminKeyB -Name 'gateway-b'

Write-Host '=== 3. 创建开发 / 预发环境 ==='
$devEnv = Invoke-Cardo POST '/api/gateway/environments' @{
    name        = '开发环境'
    description = '本地开发与联调；所有边界案例都挂在这里'
    sortOrder   = 1
}
$stgEnv = Invoke-Cardo POST '/api/gateway/environments' @{
    name        = '预发环境'
    description = '发布前验证；从开发环境复制，不复制 API 密钥'
    sortOrder   = 2
}

$dev = Invoke-Cardo POST "/api/gateway/environments/$($devEnv.id)/deployments" @{
    name         = '开发网关'
    adminUrl     = 'http://127.0.0.1:9180'
    dataPlaneUrl = 'http://127.0.0.1:9080'
    adminKey     = $adminKey
    viewerKey    = $viewerKey
    sortOrder    = 1
}
$stg = Invoke-Cardo POST "/api/gateway/environments/$($stgEnv.id)/deployments" @{
    name         = '预发网关'
    adminUrl     = 'http://127.0.0.1:9181'
    dataPlaneUrl = 'http://127.0.0.1:9081'
    adminKey     = $adminKeyB
    viewerKey    = $viewerKeyB
    sortOrder    = 1
}

Write-Host "  开发网关 $($dev.id)"
Write-Host "  预发网关 $($stg.id)"

Write-Host '=== 4. 探测插件目录 ==='
foreach ($deployment in @($dev, $stg)) {
    $probe = Invoke-Cardo POST "/api/gateway/deployments/$($deployment.id)/probe"
    Write-Host "  $($deployment.name)：$($probe.pluginCount) 个 HTTP 插件，$($probe.streamPluginCount) 个 stream 插件"
}

function Initialize-SimulationDataset {
    param($DeploymentId, $PrimaryHost, $SecondaryHost)

Write-Host '=== 5. 创建业务应用 ==='
function New-Application {
    param($DeploymentId, $Name, $Description, $ResourceIdentifier)

    return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/applications" @{
        name               = $Name
        description        = $Description
        resourceIdentifier = $ResourceIdentifier
        enabled            = $true
    }
}

$appOrders = New-Application -DeploymentId $DeploymentId -Name '订单服务' -Description '订单查询、写入与内部查询' -ResourceIdentifier 'urn:cardo:resource:orders'
$appBilling = New-Application -DeploymentId $DeploymentId -Name '账单服务' -Description '账单查询，使用 OIDC 身份令牌' -ResourceIdentifier 'urn:cardo:resource:billing'
$appOpen = New-Application -DeploymentId $DeploymentId -Name '开放平台' -Description '对外公开的示例接口' -ResourceIdentifier $null
$appOps = New-Application -DeploymentId $DeploymentId -Name '运维演示' -Description '限流、熔断、缓存、校验、L4 等边界案例' -ResourceIdentifier $null

Write-Host '=== 6. 创建上游集群 ==='
function New-Cluster {
    param($DeploymentId, $Name, $Description, $Scheme, $HostName, $Port, $LbType = 'roundrobin', $HealthCheck = $true)

    $cluster = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/clusters" @{
        name                        = $Name
        description                 = $Description
        scheme                      = $Scheme
        lbType                      = $LbType
        hashOn                      = $null
        hashKey                     = $null
        passHost                    = 'node'
        upstreamHost                = $null
        connectTimeout              = 6
        sendTimeout                 = 60
        readTimeout                 = 60
        retries                     = 1
        retryTimeout                = $null
        healthCheckEnabled          = $HealthCheck
        healthCheckType             = $(if ($Scheme -eq 'tcp') { 'tcp' } else { 'http' })
        healthCheckPath             = '/'
        healthCheckInterval         = 5
        healthCheckTimeout          = 3
        healthCheckHealthy          = 2
        healthCheckUnhealthy        = 3
        passiveHealthCheckEnabled   = $false
        passiveHealthyHttpStatuses  = @()
        passiveUnhealthyHttpStatuses = @()
        passiveHealthySuccesses     = 3
        passiveUnhealthyHttpFailures = 3
        passiveUnhealthyTcpFailures = 3
        passiveUnhealthyTimeouts    = 3
        keepalivePoolSize           = 60
        keepalivePoolIdleTimeout    = 60
        keepalivePoolRequests       = 1000
        warmUpEnabled               = $false
        warmUpSeconds               = 60
        warmUpMinWeightPercent      = 10
        tlsVerify                   = $null
        tlsClientCertId             = $null
        tlsCaCerts                  = $null
    }

    Invoke-Cardo POST "/api/gateway/clusters/$($cluster.id)/destinations" @{
        host    = $HostName
        port    = $Port
        weight  = 100
        enabled = $true
    } | Out-Null

    return $cluster
}

$clusterOrders = New-Cluster -DeploymentId $DeploymentId -Name '订单主集群' -Description '订单服务主实例' -Scheme 'http' -HostName $PrimaryHost -Port 8080
$clusterGray = New-Cluster -DeploymentId $DeploymentId -Name '订单灰度集群' -Description '订单服务灰度实例' -Scheme 'http' -HostName $SecondaryHost -Port 8080
$clusterBilling = New-Cluster -DeploymentId $DeploymentId -Name '账单服务集群' -Description '账单服务实例' -Scheme 'http' -HostName $PrimaryHost -Port 8080
$clusterOpen = New-Cluster -DeploymentId $DeploymentId -Name '开放平台集群' -Description '开放平台示例实例' -Scheme 'http' -HostName $SecondaryHost -Port 8080
$clusterBroken = New-Cluster -DeploymentId $DeploymentId -Name '故障上游' -Description '故意不可达，用于熔断案例' -Scheme 'http' -HostName $PrimaryHost -Port 9999 -HealthCheck $false
$clusterTcp = New-Cluster -DeploymentId $DeploymentId -Name 'TCP 回显集群' -Description '四层回显服务' -Scheme 'tcp' -HostName 'tcp-echo' -Port 9000 -HealthCheck $false

Write-Host '=== 7. 创建调用方分组与调用方 ==='
$groupPartner = Invoke-Cardo POST "/api/gateway/deployments/$($DeploymentId)/consumer-groups" @{
    name        = '合作方'
    description = '外部合作方，共享调用配额'
    plugins     = @{}
    enabled     = $true
}
$groupInternal = Invoke-Cardo POST "/api/gateway/deployments/$($DeploymentId)/consumer-groups" @{
    name        = '内部服务'
    description = '内部批处理与后台任务'
    plugins     = @{}
    enabled     = $true
}

function New-Consumer {
    param($DeploymentId, $Username, $DisplayName, $GroupId)

    return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/consumers" @{
        username        = $Username
        displayName     = $DisplayName
        enabled         = $true
        consumerGroupId = $GroupId
    }
}

$consumerOrders = New-Consumer -DeploymentId $DeploymentId -Username 'partner_orders' -DisplayName '合作方订单系统' -GroupId $groupPartner.id
$consumerReports = New-Consumer -DeploymentId $DeploymentId -Username 'partner_reports' -DisplayName '合作方报表系统' -GroupId $groupPartner.id
$consumerBatch = New-Consumer -DeploymentId $DeploymentId -Username 'internal_batch' -DisplayName '内部批处理任务' -GroupId $groupInternal.id

Write-Host '=== 8. 创建接入规则 ==='
function New-Route {
    param($DeploymentId, $Payload)

    $route = @{
        kind             = $(if ($Payload.ContainsKey('kind')) { $Payload.kind } else { 'http' })
        applicationId    = $Payload.applicationId
        name             = $Payload.name
        description      = $Payload.description
        hosts            = $(if ($Payload.ContainsKey('hosts')) { $Payload.hosts } else { @() })
        paths            = $(if ($Payload.ContainsKey('paths')) { $Payload.paths } else { @() })
        vars             = $(if ($Payload.ContainsKey('vars')) { $Payload.vars } else { @() })
        remoteAddrs      = $(if ($Payload.ContainsKey('remoteAddrs')) { $Payload.remoteAddrs } else { @() })
        methods          = $(if ($Payload.ContainsKey('methods')) { $Payload.methods } else { @() })
        methodScopes     = $(if ($Payload.ContainsKey('methodScopes')) { $Payload.methodScopes } else { @{} })
        priority         = $(if ($Payload.ContainsKey('priority')) { $Payload.priority } else { 10 })
        enableWebsocket  = $false
        protection       = $Payload.protection
        upstreamClusterId = $Payload.upstreamClusterId
        trafficSplit     = $(if ($Payload.ContainsKey('trafficSplit')) { $Payload.trafficSplit } else { @{ rules = @() } })
        consumerBinding  = $(if ($Payload.ContainsKey('consumerBinding')) { $Payload.consumerBinding } else { $null })
        serverAddr       = $null
        serverPort       = $(if ($Payload.ContainsKey('serverPort')) { $Payload.serverPort } else { $null })
        remoteAddr       = $null
        sni              = $null
        snis             = @()
        tlsPassthrough   = $false
        plugins          = $(if ($Payload.ContainsKey('plugins')) { $Payload.plugins } else { @{} })
        enabled          = $true
    }

    # PowerShell 会把单元素数组展开成对象；这里强制还原 API 需要的数组形状。
    $route.paths = @($route.paths)
    $route.methods = @($route.methods)
    $route.hosts = @($route.hosts)
    $route.vars = @($route.vars)
    $route.remoteAddrs = @($route.remoteAddrs)
    $route.snis = @($route.snis)
    if ($null -ne $route.trafficSplit -and $null -ne $route.trafficSplit.rules) {
        $route.trafficSplit.rules = @($route.trafficSplit.rules)
        foreach ($rule in $route.trafficSplit.rules) {
            $rule.conditions = @($rule.conditions)
            $rule.targets = @($rule.targets)
        }
    }
    if ($null -ne $route.consumerBinding -and $null -ne $route.consumerBinding.consumerIds) {
        $route.consumerBinding.consumerIds = @($route.consumerBinding.consumerIds)
    }

    return Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/routes" $route
}

$routeOrdersRead = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOrders.id
    name             = '订单查询'
    description      = '匿名查询订单列表，带窗口限流与请求 ID'
    paths            = @(@{ value = '/api/orders'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 20
    plugins          = @{
        'limit-count' = @{
            count                  = 60
            time_window            = 60
            key                    = 'remote_addr'
            key_type               = 'var'
            policy                 = 'local'
            rejected_code          = 429
            show_limit_quota_header = $true
        }
    }
}

$routeOrdersWrite = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOrders.id
    name             = '订单写入'
    description      = '合作方写入订单，按调用方限流并校验请求体'
    paths            = @(@{ value = '/api/orders'; type = 'prefix' })
    methods          = @('POST')
    protection       = 'api_key'
    upstreamClusterId = $clusterOrders.id
    priority         = 30
    consumerBinding  = @{
        mode            = 'group'
        consumerIds     = @()
        consumerGroupId = $groupPartner.id
    }
    plugins          = @{
        'limit-count' = @{
            count                  = 30
            time_window            = 60
            key                    = 'consumer_name'
            key_type               = 'var'
            policy                 = 'local'
            rejected_code          = 429
            show_limit_quota_header = $true
        }
    }
}

$routeOrdersDetail = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOrders.id
    name             = '订单详情'
    description      = '参数化路径示例：/api/orders/{id}'
    paths            = @(@{ value = '/v2/orders/:id'; type = 'parameterized' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 40
}

$routeOrdersInternal = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOrders.id
    name             = '订单内部查询'
    description      = 'OIDC 身份令牌 + 方法级权限范围'
    paths            = @(@{ value = '/api/internal/orders'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'bearer'
    upstreamClusterId = $clusterOrders.id
    priority         = 50
    methodScopes     = @{ GET = @('orders.read') }
}

$routeBilling = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appBilling.id
    name             = '账单查询'
    description      = 'OIDC 身份令牌，受众为账单资源'
    paths            = @(@{ value = '/api/billing'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'bearer'
    upstreamClusterId = $clusterBilling.id
    priority         = 50
}

$routeGray = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = '灰度验证'
    description      = '请求头 X-Gray: on 时按 50/50 分流'
    paths            = @(@{ value = '/api/gray'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 60
    trafficSplit     = @{
        rules = @(
            @{
                conditions = @(@{ subject = 'header:X-Gray'; operator = '=='; values = @('on') })
                targets    = @(
                    @{ clusterId = $clusterGray.id; weight = 50 },
                    @{ clusterId = $clusterOrders.id; weight = 50 }
                )
            }
        )
    }
}

$routeCors = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOpen.id
    name             = '跨域示例'
    description      = '允许 demo.cardo.local 跨域调用'
    paths            = @(@{ value = '/api/cors'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOpen.id
    priority         = 60
    plugins          = @{
        'cors' = @{
            allow_origins    = 'https://demo.cardo.local'
            allow_methods    = 'GET,POST,OPTIONS'
            allow_headers    = 'Accept,Content-Type,Authorization,X-Request-Id'
            expose_headers   = 'X-Request-Id'
            max_age          = 600
            allow_credential = $true
        }
    }
}

$routeRateLimit = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = '限流示例'
    description      = '漏桶限速：每秒 2 个请求，允许突发 2 个'
    paths            = @(@{ value = '/api/rate-limit'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 60
    plugins          = @{
        'limit-req' = @{
            rate          = 2
            burst         = 2
            key           = 'remote_addr'
            key_type      = 'var'
            policy        = 'local'
            rejected_code = 429
            nodelay       = $false
        }
    }
}

$routeBreaker = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = '熔断示例'
    description      = '故障上游连续失败后触发熔断'
    paths            = @(@{ value = '/api/breaker'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterBroken.id
    priority         = 60
    plugins          = @{
        'api-breaker' = @{
            break_response_code = 502
            max_breaker_sec     = 30
            unhealthy           = @{ http_statuses = @(500, 502, 503); failures = 2 }
            healthy             = @{ http_statuses = @(200); successes = 2 }
            break_response_body = '{"error":"upstream_breaker_open","source":"cardo-demo"}'
            break_response_headers = @(@{ key = 'X-Breaker'; value = 'open' })
        }
    }
}

$routeCache = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = '缓存示例'
    description      = 'GET 响应缓存 60 秒'
    paths            = @(@{ value = '/api/cache'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 60
    plugins          = @{
        'proxy-cache' = @{
            cache_zone       = 'disk_cache_one'
            cache_strategy   = 'disk'
            cache_ttl        = 60
            cache_method     = @('GET')
            cache_http_status = @(200)
            cache_key        = @('$uri')
            hide_cache_headers = $false
        }
    }
}

$routeRewrite = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = '响应头改写示例'
    description      = '只增加响应头，不改状态码与响应体'
    paths            = @(@{ value = '/api/rewrite'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 60
    plugins          = @{
        'response-rewrite' = @{
            headers = @{ set = @{ 'X-Demo-Rewrite' = 'on' } }
        }
    }
}

$routeValidate = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = '请求校验示例'
    description      = '请求体必须包含至少 2 个字符的 name'
    paths            = @(@{ value = '/api/validate'; type = 'prefix' })
    methods          = @('POST')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 60
    plugins          = @{
        'request-validation' = @{
            body_schema   = @{
                type       = 'object'
                required   = @('name')
                properties = @{ name = @{ type = 'string'; minLength = 2 } }
            }
            rejected_code = 400
        }
    }
}

$routeIpAllow = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = 'IP 白名单示例'
    description      = '只允许本机与容器网段访问'
    paths            = @(@{ value = '/api/ip-allow'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 60
    plugins          = @{
        'ip-restriction' = @{
            whitelist     = @('127.0.0.1/32', '10.89.0.0/16')
            response_code = 403
        }
    }
}

$routeIpDeny = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = 'IP 黑名单示例'
    description      = '容器网段被拉黑，用于验证 403'
    paths            = @(@{ value = '/api/ip-deny'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOrders.id
    priority         = 60
    plugins          = @{
        'ip-restriction' = @{
            blacklist     = @('10.89.0.0/16', '127.0.0.1/32')
            response_code = 403
        }
    }
}

$routeCorsConditional = New-Route -DeploymentId $DeploymentId -Payload @{
    applicationId    = $appOps.id
    name             = '跨域条件示例'
    description      = '路由要求 X-Demo: on；预检不带该头会 404'
    paths            = @(@{ value = '/api/cors-conditional'; type = 'prefix' })
    methods          = @('GET')
    protection       = 'anonymous'
    upstreamClusterId = $clusterOpen.id
    priority         = 60
    vars             = @(@{ subject = 'header:X-Demo'; operator = '=='; values = @('on') })
    plugins          = @{
        'cors' = @{
            allow_origins    = 'https://demo.cardo.local'
            allow_methods    = 'GET,OPTIONS'
            allow_headers    = 'Accept,Content-Type,X-Demo'
            max_age          = 600
            allow_credential = $true
        }
    }
}

$routeTcp = New-Route -DeploymentId $DeploymentId -Payload @{
    kind             = 'stream'
    applicationId    = $appOps.id
    name             = 'TCP 回显'
    description      = '四层监听 9100，转发到 tcp-echo:9000'
    protection       = 'anonymous'
    upstreamClusterId = $clusterTcp.id
    serverPort       = 9100
    priority         = 10
    plugins          = @{
        'ip-restriction' = @{
            whitelist     = @('10.89.0.0/16', '127.0.0.1/32')
            response_code = 403
        }
    }
}

Write-Host '=== 9. 设置全局插件 ==='
Invoke-Cardo PUT "/api/gateway/deployments/$($DeploymentId)/global-plugins" @{
    plugins = @{
        'request-id' = @{
            header_name         = 'X-Request-Id'
            include_in_response = $true
            algorithm           = 'uuid'
        }
    }
    version = $null
} | Out-Null

}

Write-Host '=== 5. 初始化开发环境数据集 ==='
Initialize-SimulationDataset -DeploymentId $dev.id -PrimaryHost 'upstream-a' -SecondaryHost 'upstream-b'
Write-Host '=== 6. 初始化预发环境数据集 ==='
Initialize-SimulationDataset -DeploymentId $stg.id -PrimaryHost 'upstream-b' -SecondaryHost 'upstream-a'

Write-Host '=== 7. 写入 API 密钥、证书与插件元数据 ==='
foreach ($item in @(@{ Name = '开发网关'; Stage = 'dev' }, @{ Name = '预发网关'; Stage = 'staging' })) {
    & dotnet run --project (Join-Path $repoRoot 'tools\Cardo.SeedSim\Cardo.SeedSim.csproj') -- `
        --deployment $item.Name `
        --stage $item.Stage `
        --keys $secrets['CARDO_KEYS_PATH'] `
        --connection $dbConnection
    if ($LASTEXITCODE -ne 0) {
        throw "种子工具执行失败：$($item.Name)"
    }
}

Write-Host '=== 8. 发布开发环境 ==='
$devRelease = Publish-Deployment -DeploymentId $dev.id -Note '初始化开发模拟环境'
Write-Host "  开发环境发布 v$($devRelease.summary.version)"

Write-Host '=== 9. 发布预发环境 ==='
$stgRelease = Publish-Deployment -DeploymentId $stg.id -Note '初始化预发模拟环境'
Write-Host "  预发环境发布 v$($stgRelease.summary.version)"

Write-Host ''
Write-Host '=== 完成 ==='
Write-Host "开发环境：http://127.0.0.1:9080  （部署 $($dev.id)）"
Write-Host "预发环境：http://127.0.0.1:9081  （部署 $($stg.id)）"
Write-Host 'API 密钥明文只在种子工具输出与本脚本配置中；界面只显示前缀。'
Write-Host '开发环境密钥：'
Write-Host '  partner_orders   cardo_dev_orders_2026_9f3a7c1e'
Write-Host '  partner_reports  cardo_dev_reports_2026_4b8d2f6a'
Write-Host '  internal_batch   cardo_dev_batch_2026_7c1e5a9d'
Write-Host '预发环境密钥：'
Write-Host '  partner_orders   cardo_stg_orders_2026_9f3a7c1e'
Write-Host '  partner_reports  cardo_stg_reports_2026_4b8d2f6a'
Write-Host '  internal_batch   cardo_stg_batch_2026_7c1e5a9d'
