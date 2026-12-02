param(
    [string]$BaseUrl = 'http://127.0.0.1:5080',
    [string]$UserName = 'admin',
    [string]$Password = 'CardoDemo!2026',
    [string]$EnvironmentName = 'M2 Demo',
    [switch]$SkipDriftWait
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

. (Join-Path $PSScriptRoot 'lib\DevSecrets.ps1')
$secrets = Initialize-CardoDevSecrets -RepoRoot (Split-Path -Parent $PSScriptRoot)
$adminKey = $secrets['CARDO_ADMIN_KEY']
$adminKeyB = $secrets['CARDO_ADMIN_KEY_B']
$viewerKey = $secrets['CARDO_VIEWER_KEY']
$viewerKeyB = $secrets['CARDO_VIEWER_KEY_B']

function Invoke-Cardo {
    param(
        [string]$Method,
        [string]$Path,
        $Body
    )

    $params = @{
        Uri         = "$BaseUrl$Path"
        Method      = $Method
        WebSession  = $session
        Headers     = @{ 'X-Requested-With' = 'cardo-console' }
        ContentType = 'application/json'
    }

    if ($null -ne $Body) {
        $params.Body = ($Body | ConvertTo-Json -Depth 12)
    }

    try {
        return Invoke-RestMethod @params
    }
    catch {
        $detail = ''
        if ($_.Exception.Response) {
            $stream = $_.Exception.Response.GetResponseStream()
            $reader = New-Object System.IO.StreamReader($stream)
            $detail = $reader.ReadToEnd()
        }

        throw "$Method $Path 失败：$($_.Exception.Message) $detail"
    }
}

function Wait-Release {
    param([string]$DeploymentId, [string]$ReleaseId, [int]$TimeoutSeconds = 120)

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

    throw "发布 $ReleaseId 超时。"
}

function Publish {
    param([string]$DeploymentId, [string]$Note)

    $release = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/releases" @{ note = $Note }
    Write-Host "  已提交发布 $($release.id)（v$($release.version)）"
    return Wait-Release -DeploymentId $DeploymentId -ReleaseId $release.id
}

function Publish-IfChanged {
    param([string]$DeploymentId, [string]$Note)

    try {
        return Publish -DeploymentId $DeploymentId -Note $Note
    }
    catch {
        if ($_.Exception.Message -notmatch 'no_changes') { throw }
        Write-Host '  草稿已与运行时一致，跳过发布。'
        return $null
    }
}

function Ensure-Environment {
    $list = Invoke-Cardo GET '/api/gateway/environments?pageSize=100'
    $env = $list.items | Where-Object { $_.name -eq $EnvironmentName } | Select-Object -First 1

    if (-not $env) {
        $env = Invoke-Cardo POST '/api/gateway/environments' @{
            name        = $EnvironmentName
            description = 'M2 demo: clone, fork, compensation, drift, rollback'
            sortOrder   = 0
        }
        Write-Host "创建环境 $EnvironmentName"
    }

    return $env
}

function Ensure-Deployment {
    param(
        [string]$EnvironmentId,
        [string]$Name,
        [string]$AdminUrl,
        [string]$AdminKey,
        [string]$ViewerKey
    )

    $list = Invoke-Cardo GET "/api/gateway/environments/$EnvironmentId/deployments?pageSize=100"
    $deployment = $list.items | Where-Object { $_.name -eq $Name } | Select-Object -First 1

    if ($deployment) {
        Write-Host "复用部署 $Name"
        return $deployment
    }

    $deployment = Invoke-Cardo POST "/api/gateway/environments/$EnvironmentId/deployments" @{
        name      = $Name
        adminUrl  = $AdminUrl
        adminKey  = $AdminKey
        viewerKey = $ViewerKey
        sortOrder = 0
    }

    Write-Host "创建部署 $Name"
    return $deployment
}

function Ensure-Application {
    param([string]$DeploymentId, [string]$Name)

    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/applications?pageSize=100"
    $app = $list.items | Where-Object { $_.name -eq $Name } | Select-Object -First 1

    if (-not $app) {
        $app = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/applications" @{
            name               = $Name
            description        = 'Demo anonymous application'
            resourceIdentifier = $null
            enabled            = $true
        }
        Write-Host "  创建应用 $Name"
    }

    return $app
}

function Ensure-Cluster {
    param([string]$DeploymentId, [string]$Name, [string]$HostName, [int]$Port, [string]$Description = 'Demo upstream', [int]$Retries = 1)

    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/clusters?pageSize=100"
    $cluster = $list.items | Where-Object { $_.name -eq $Name } | Select-Object -First 1

    if (-not $cluster) {
        $cluster = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/clusters" @{
            name                 = $Name
            description          = $Description
            scheme               = 'http'
            lbType               = 'roundrobin'
            passHost             = 'node'
            upstreamHost         = $null
            connectTimeout       = 6
            sendTimeout          = 60
            readTimeout          = 60
            retries              = $Retries
            healthCheckEnabled   = $true
            healthCheckPath      = '/'
            healthCheckInterval  = 5
            healthCheckTimeout   = 3
            healthCheckHealthy   = 2
            healthCheckUnhealthy = 3
        }
        Write-Host "  创建上游 $Name"
    }

    $detail = Invoke-Cardo GET "/api/gateway/clusters/$($cluster.id)"

    if ($detail.description -ne $Description -or $detail.retries -ne $Retries) {
        Invoke-Cardo PUT "/api/gateway/clusters/$($detail.id)" @{
            cluster = @{
                name                 = $detail.name
                description          = $Description
                scheme               = $detail.scheme
                lbType               = $detail.lbType
                passHost             = $detail.passHost
                upstreamHost         = $detail.upstreamHost
                connectTimeout       = $detail.connectTimeout
                sendTimeout          = $detail.sendTimeout
                readTimeout          = $detail.readTimeout
                retries              = $Retries
                healthCheckEnabled   = $detail.healthCheckEnabled
                healthCheckPath      = $detail.healthCheckPath
                healthCheckInterval  = $detail.healthCheckInterval
                healthCheckTimeout   = $detail.healthCheckTimeout
                healthCheckHealthy   = $detail.healthCheckHealthy
                healthCheckUnhealthy = $detail.healthCheckUnhealthy
            }
            version = $detail.version
        } | Out-Null
        Write-Host "  更新上游 $Name（描述/重试）"
    }

    if (($detail.destinations | Where-Object { $_.host -eq $HostName -and $_.port -eq $Port }).Count -eq 0) {
        Invoke-Cardo POST "/api/gateway/clusters/$($cluster.id)/destinations" @{
            host = $HostName; port = $Port; weight = 1; enabled = $true
        } | Out-Null
        Write-Host "  添加目标 $HostName`:$Port"
    }

    return $detail
}

function Ensure-Route {
    param(
        [string]$DeploymentId,
        [string]$ApplicationId,
        [string]$ClusterId,
        [string]$Name,
        [string]$Path,
        [int]$Priority = 0
    )

    $list = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId/routes?pageSize=100"
    $route = $list.items | Where-Object { $_.name -eq $Name } | Select-Object -First 1

    $payload = @{
        applicationId      = $ApplicationId
        name               = $Name
        description        = 'M2 demo anonymous route'
        hosts              = @()
        path               = $Path
        pathType           = 'prefix'
        methods            = @('GET')
        priority           = $Priority
        protection         = 'anonymous'
        requiredScopes     = @()
        upstreamClusterId  = $ClusterId
        plugins            = @{ 'request-id' = @{ header_name = 'X-Request-Id'; include_in_response = $true } }
        enabled            = $true
    }

    if (-not $route) {
        $route = Invoke-Cardo POST "/api/gateway/deployments/$DeploymentId/routes" $payload
        Write-Host "  创建路由 $Name -> $Path"
        return $route
    }

    if ($route.path -ne $Path -or $route.priority -ne $Priority -or -not $route.enabled) {
        $routeBody = $payload.Clone()
        $routeBody.Remove('version')
        $route = Invoke-Cardo PUT "/api/gateway/routes/$($route.id)" @{
            route   = $routeBody
            version = $route.version
        }
        Write-Host "  更新路由 $Name -> $Path (priority $Priority)"
    }

    return $route
}

function Set-AdminUrl {
    param([string]$DeploymentId, [string]$AdminUrl)

    $detail = Invoke-Cardo GET "/api/gateway/deployments/$DeploymentId"
    if ($detail.summary.adminUrl -eq $AdminUrl) {
        return
    }

    Invoke-Cardo PUT "/api/gateway/deployments/$DeploymentId" @{
        name      = $detail.summary.name
        adminUrl  = $AdminUrl
        sortOrder = $detail.summary.sortOrder
        version   = $detail.summary.version
    } | Out-Null
    Write-Host "  部署 Admin URL -> $AdminUrl"
}

# ---------------------------------------------------------------- login
. (Join-Path $PSScriptRoot 'lib\DevSession.ps1')
Connect-CardoSession -Session $session -BaseUrl $BaseUrl -UserName $UserName -Password $Password | Out-Null
Write-Host "已登录 $UserName"

$environment = Ensure-Environment

$deploymentA = Ensure-Deployment -EnvironmentId $environment.id -Name 'gateway-a' `
    -AdminUrl 'http://127.0.0.1:9180' -AdminKey $adminKey -ViewerKey $viewerKey
$deploymentB = Ensure-Deployment -EnvironmentId $environment.id -Name 'gateway-b' `
    -AdminUrl 'http://127.0.0.1:9181' -AdminKey $adminKeyB -ViewerKey $viewerKeyB

# ---------------------------------------------------------------- A config
$app = Ensure-Application -DeploymentId $deploymentA.id -Name 'orders'
$clusterA = Ensure-Cluster -DeploymentId $deploymentA.id -Name 'orders-upstream-a' -HostName 'upstream-a' -Port 8080
Ensure-Route -DeploymentId $deploymentA.id -ApplicationId $app.id -ClusterId $clusterA.id -Name 'catalog' -Path '/catalog' | Out-Null
# HAProxy 在 A/B 之间轮询，需要一条两边都有的路径来演示故障切换。
Ensure-Route -DeploymentId $deploymentA.id -ApplicationId $app.id -ClusterId $clusterA.id -Name 'shared' -Path '/shared' | Out-Null

$releasesA = Invoke-Cardo GET "/api/gateway/deployments/$($deploymentA.id)/releases?pageSize=100"
if (($releasesA.items | Where-Object { $_.status -eq 'converged' }).Count -eq 0) {
    Write-Host '发布 A ...'
    Publish -DeploymentId $deploymentA.id -Note 'initial A config' | Out-Null
}
else {
    Publish-IfChanged -DeploymentId $deploymentA.id -Note 'sync A shared route' | Out-Null
}

# ---------------------------------------------------------------- clone A -> B
$appsB = Invoke-Cardo GET "/api/gateway/deployments/$($deploymentB.id)/applications?pageSize=100"
if ($appsB.total -eq 0) {
    Write-Host '克隆 A 的草稿到 B ...'
    $clone = Invoke-Cardo POST "/api/gateway/deployments/$($deploymentA.id)/clone" @{ targetDeploymentId = $deploymentB.id }
    Write-Host "  克隆生成 $($clone.applications) 个应用、$($clone.routes) 条路由"
}

$releasesB = Invoke-Cardo GET "/api/gateway/deployments/$($deploymentB.id)/releases?pageSize=100"
if (($releasesB.items | Where-Object { $_.status -eq 'converged' }).Count -eq 0) {
    Write-Host '发布 B ...'
    Publish -DeploymentId $deploymentB.id -Note 'initial B config cloned from A' | Out-Null
}

# ---------------------------------------------------------------- fork B
$appB = Ensure-Application -DeploymentId $deploymentB.id -Name 'orders'
$clusterB = Ensure-Cluster -DeploymentId $deploymentB.id -Name 'orders-upstream-a' -HostName 'upstream-b' -Port 8080
Ensure-Route -DeploymentId $deploymentB.id -ApplicationId $appB.id -ClusterId $clusterB.id -Name 'catalog' -Path '/catalog-b' | Out-Null
Ensure-Route -DeploymentId $deploymentB.id -ApplicationId $appB.id -ClusterId $clusterB.id -Name 'shared' -Path '/shared' | Out-Null
Write-Host '发布 B 的分叉配置 ...'
Publish -DeploymentId $deploymentB.id -Note 'B forks path and upstream' | Out-Null

# ---------------------------------------------------------------- fault compensation
Write-Host '演示故障补偿：B 第 3 个写请求失败 ...'
try { Invoke-RestMethod -Method Post -Uri 'http://127.0.0.1:9281/__fault/reset' | Out-Null } catch { }
Set-AdminUrl -DeploymentId $deploymentB.id -AdminUrl 'http://127.0.0.1:9281'

# 交替 priority / 描述，保证每次重跑都至少有 3 个写请求（第 3 个被注入失败）。
$routeList = Invoke-Cardo GET "/api/gateway/deployments/$($deploymentB.id)/routes?pageSize=100"
$catalogRoute = $routeList.items | Where-Object { $_.name -eq 'catalog' } | Select-Object -First 1
$secondaryRoute = $routeList.items | Where-Object { $_.name -eq 'catalog-secondary' } | Select-Object -First 1
$catalogPriority = if ($catalogRoute -and $catalogRoute.priority -eq 0) { 10 } else { 0 }
$secondaryPriority = if ($secondaryRoute -and $secondaryRoute.priority -eq 0) { 10 } else { 0 }

$clusterList = Invoke-Cardo GET "/api/gateway/deployments/$($deploymentB.id)/clusters?pageSize=100"
$secondaryCluster = $clusterList.items | Where-Object { $_.name -eq 'orders-secondary' } | Select-Object -First 1
$nextRetries = if ($secondaryCluster -and $secondaryCluster.retries -eq 1) { 2 } else { 1 }

$clusterB2 = Ensure-Cluster -DeploymentId $deploymentB.id -Name 'orders-secondary' -HostName 'upstream-a' -Port 8080 `
    -Retries $nextRetries
Ensure-Route -DeploymentId $deploymentB.id -ApplicationId $appB.id -ClusterId $clusterB2.id `
    -Name 'catalog-secondary' -Path '/catalog-secondary' -Priority $secondaryPriority | Out-Null
Ensure-Route -DeploymentId $deploymentB.id -ApplicationId $appB.id -ClusterId $clusterB.id `
    -Name 'catalog' -Path '/catalog-b2' -Priority $catalogPriority | Out-Null
$failed = Publish -DeploymentId $deploymentB.id -Note 'fault injection demo'

if ($failed.summary.status -ne 'rolled_back') {
    Write-Warning "预期 rolled_back，实际 $($failed.summary.status)"
}
else {
    Write-Host '  B 已补偿回旧配置并继续服务。'
}

Set-AdminUrl -DeploymentId $deploymentB.id -AdminUrl 'http://127.0.0.1:9181'
try { Invoke-RestMethod -Method Post -Uri 'http://127.0.0.1:9281/__fault/reset' | Out-Null } catch { }
try {
    Publish -DeploymentId $deploymentB.id -Note 'retry after restoring admin url' | Out-Null
}
catch {
    if ($_.Exception.Message -notmatch 'no_changes') { throw }
    Write-Host '  草稿已与运行时一致，跳过重发。'
}

# ---------------------------------------------------------------- drift + reconcile
Write-Host '制造外部漂移 ...'
$bRoutes = Invoke-RestMethod -Uri 'http://127.0.0.1:9181/apisix/admin/routes?page_size=100' `
    -Headers @{ 'X-API-KEY' = $adminKeyB }
$managed = $bRoutes.list | Where-Object {
    $_.value.labels.'managed-by' -eq 'cardo' -and $_.value.labels.'cardo-deployment' -eq $deploymentB.id
} | Select-Object -First 1

if ($managed) {
    $managed.value.priority = [int]$managed.value.priority + 100
    # APISIX 拒绝 PUT 回只读字段，去掉 create_time / update_time。
    $managed.value.PSObject.Properties.Remove('create_time')
    $managed.value.PSObject.Properties.Remove('update_time')
    Invoke-RestMethod -Method Put -Uri "http://127.0.0.1:9181/apisix/admin/routes/$($managed.value.id)" `
        -Headers @{ 'X-API-KEY' = $adminKeyB; 'Content-Type' = 'application/json' } `
        -Body ($managed.value | ConvertTo-Json -Depth 12) | Out-Null

    if (-not $SkipDriftWait) {
        Write-Host '  等待 65 秒漂移轮询 ...'
        Start-Sleep -Seconds 65
    }

    $drift = Invoke-Cardo GET "/api/gateway/deployments/$($deploymentB.id)/drift?pageSize=20"
    $open = $drift.items | Where-Object { $_.status -eq 'open' } | Select-Object -First 1
    Write-Host "  漂移报告：$($open.summary)"

    if ($open) {
        Write-Host '  人工收敛 ...'
        $run = Invoke-Cardo POST "/api/gateway/deployments/$($deploymentB.id)/reconcile"
        Write-Host "  收敛结果：$($run.status)"
    }
}

# ---------------------------------------------------------------- rollback
$history = Invoke-Cardo GET "/api/gateway/deployments/$($deploymentB.id)/releases?pageSize=100"
$converged = $history.items | Where-Object { $_.status -eq 'converged' } | Sort-Object version
if ($converged.Count -ge 2) {
    $target = $converged[-2]
    Write-Host "回滚 B 到 v$($target.version) ..."
    $rollback = Invoke-Cardo POST "/api/gateway/deployments/$($deploymentB.id)/releases/$($target.id)/rollback" @{ note = 'demo rollback' }
    Wait-Release -DeploymentId $deploymentB.id -ReleaseId $rollback.id | Out-Null
}

Write-Host ''
Write-Host 'M2 演示完成。检查面板：环境与部署、发布记录、漂移、收敛记录。'
