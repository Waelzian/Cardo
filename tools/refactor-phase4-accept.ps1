param(
    [switch]$Reset,
    [switch]$SkipImages,
    [string]$PanelBase = 'http://localhost:5080',
    [string]$IdpBase = 'http://localhost:5081'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Web

$repoRoot = Split-Path -Parent $PSScriptRoot
$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    throw "未找到 Podman：$podman"
}

. (Join-Path $PSScriptRoot 'lib\DevPanelSession.ps1')

$secrets = @{}
foreach ($line in Get-Content (Join-Path $repoRoot 'deploy\secrets\dev.env')) {
    if ($line -match '^\s*([A-Za-z0-9_]+)\s*=\s*(.*)\s*$') {
        $secrets[$Matches[1]] = $Matches[2]
    }
}

$approverName = 'phase4-approver'
$approverPassword = 'Phase4Approver!2026'
$nodeName = 'phase4-node'
$hostPorts = @{ whoami = 18080; postgres = 15432; redis = 16379; apisixHttp = 19080; apisixAdmin = 19180; idp = 15081 }

function Assert-Cardo([bool]$Condition, [string]$Message, $Value = $null) {
    if ($Condition) {
        Write-Host "  OK  $Message"
        return
    }
    if ($null -ne $Value) { Write-Host ($Value | ConvertTo-Json -Depth 8) }
    throw "FAIL $Message"
}

function Wait-Until([scriptblock]$Probe, [int]$Seconds, [string]$What) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $result = & $Probe
        if ($result) { return $result }
        Start-Sleep -Seconds 2
    }
    throw "等待超时：$What"
}

function Get-PodmanGateway {
    $route = (& $podman machine ssh -- "ip route | awk '/default/{print `$3; exit}'") -join "`n"
    $gateway = ($route -split "`n")[0].Trim()
    if (-not $gateway) { throw '无法读取 Podman 机器默认网关' }
    return $gateway
}

function Invoke-Panel {
    param($Client, [string]$Method, [string]$Path, $Body = $null)
    $json = if ($null -ne $Body) { $Body | ConvertTo-Json -Depth 10 } else { $null }
    return Send-CardoRequest $Client $Method $Path $json @{ 'X-Requested-With' = 'cardo-console' }
}

function Wait-Operation($Panel, [string]$DeploymentId, [int]$Seconds = 120) {
    return Wait-Until {
        $detail = (Invoke-Panel $Panel GET "/api/apps/deployments/$DeploymentId").Body | ConvertFrom-Json
        $active = $detail.operations | Where-Object { $_.status -in @('pending_approval', 'queued', 'running') } | Select-Object -First 1
        if (-not $active) { return $detail }
        $null
    } $Seconds "部署 $DeploymentId 操作结束"
}

function Approve-Operation($Approver, [string]$OperationId) {
    $result = Invoke-Panel $Approver POST "/api/apps/operations/$OperationId/approve" @{}
    Assert-Cardo ($result.Status -eq 200) "审批操作 $OperationId" $result.Body
}

function Connect-BreakGlass($Panel) {
    $body = @{ password = $secrets['CARDO_BREAK_GLASS_PASSWORD'] } | ConvertTo-Json
    $result = Send-CardoRequest $Panel POST '/auth/break-glass' $body @{ 'X-Requested-With' = 'cardo-console' }
    Assert-Cardo ($result.Status -eq 200) 'break-glass 登录' $result.Body
}

function Ensure-Approver($Panel) {
    $cli = Join-Path $repoRoot 'tools\Cardo.Cli\bin\Debug\net10.0\cardo.exe'
    if (-not (Test-Path $cli)) { throw "缺少 CLI：$cli" }
    $env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=cardo;Username=cardo;Password=$($secrets['CARDO_DB_PASSWORD'])"
    $env:ConnectionStrings__Idp = "Host=localhost;Port=5432;Database=cardo_idp;Username=cardo;Password=$($secrets['CARDO_DB_PASSWORD'])"
    $env:DataProtection__KeysPath = $secrets['CARDO_KEYS_PATH']
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $cli admin create-user --user $approverName --password $approverPassword --display 'Phase 4 Approver' --role platform-approver 2>&1 | Out-Null
    $ErrorActionPreference = $previous
}

function Ensure-Node {
    $list = (Invoke-Panel $script:Panel GET '/api/servers?limit=100').Body | ConvertFrom-Json
    $node = $list.items | Where-Object { $_.name -eq $nodeName } | Select-Object -First 1
    if (-not $node) {
        $body = @{
            name = $nodeName; hostname = 'podman-machine'; displayAddress = '127.0.0.1'
            tags = @('app-store'); readOnly = $false; maintenanceMode = $false
            filesEnabled = $false; terminalEnabled = $false; approvalActions = @()
        } | ConvertTo-Json
        $created = Invoke-Panel $script:Panel POST '/api/servers' ($body | ConvertFrom-Json)
        Assert-Cardo ($created.Status -eq 200) '创建验收节点' $created.Body
        $node = $created.Body | ConvertFrom-Json
    }
    return $node
}

function Start-Agent([string]$NodeId) {
    $gateway = Get-PodmanGateway
    & $podman machine ssh -- "mkdir -p /var/lib/cardo/apps" | Out-Null
    & $podman rm -f cardo-node-agent 2>$null | Out-Null
    $token = (Invoke-Panel $script:Panel POST "/api/servers/$NodeId/enrollment-tokens" @{}).Body | ConvertFrom-Json
    $common = @(
        '--network', 'cardo', '--add-host', "cardo-host:$gateway",
        '-v', '/run/podman/podman.sock:/var/run/docker.sock',
        '-v', '/var/lib/cardo/apps:/var/lib/cardo/apps',
        '-v', 'cardo-agent-data:/var/lib/cardo-agent',
        '-e', 'CARDO_DOCKER_HOST=unix:///var/run/docker.sock',
        '-e', 'CARDO_APP_DATA_ROOT=/var/lib/cardo/apps'
    )
    & $podman run --name cardo-node-agent @common cardo-agent-node enroll --role server `
        --panel 'https://cardo-host:5443' --token $token.token `
        --server-cert-sha256 $token.serverCertificateSha256 --data-dir /var/lib/cardo-agent 2>&1 | Out-Null
    & $podman rm -f cardo-node-agent 2>&1 | Out-Null
    & $podman run -d --name cardo-node-agent @common cardo-agent-node run --data-dir /var/lib/cardo-agent | Out-Null
    $null = Wait-Until {
        $detail = (Invoke-Panel $script:Panel GET "/api/servers/$NodeId").Body | ConvertFrom-Json
        if ($detail.agent.status -eq 'online' -and $detail.agent.dockerAvailable) { return $true }
        $null
    } 120 'Agent 上线'

    $placement = (Invoke-Panel $script:Panel GET '/api/apps/placement-nodes').Body | ConvertFrom-Json
    $candidate = $placement.items | Where-Object { $_.id -eq $NodeId } | Select-Object -First 1
    Assert-Cardo ($candidate -and $candidate.eligible) '节点具备 app-deploy 能力' $candidate
}

function Publish-Package([string]$Path) {
    $manifest = [string](Get-Content -Raw -Encoding UTF8 $Path)
    $result = Invoke-Panel $script:Panel POST '/api/apps/packages' @{ manifest = $manifest; releaseNotes = 'Phase 4 acceptance' }
    if ($result.Status -eq 200) { return ($result.Body | ConvertFrom-Json) }
    if ($result.Body -match 'package_version_exists') {
        return $null
    }
    throw "发布 $Path 失败：$($result.Status) $($result.Body)"
}

function Get-VersionId([string]$PackageId, [string]$Version) {
    $detail = (Invoke-Panel $script:Panel GET "/api/apps/packages/$PackageId").Body | ConvertFrom-Json
    return ($detail.versions | Where-Object { $_.version -eq $Version } | Select-Object -First 1).id
}

# ---------------------------------------------------------------- reset / host
if ($Reset) {
    Write-Host '==> 重置应用商店数据'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'dev-stop.ps1') 2>&1 | Out-Null
    & $podman rm -f cardo-node-agent 2>$null | Out-Null
    $appContainers = & $podman ps -a --filter 'label=cardo.app.deployment' --format '{{.ID}}'
    foreach ($id in $appContainers) { & $podman rm -f $id 2>$null | Out-Null }
    $sql = 'TRUNCATE app.package_versions, app.packages, app.deployments, app.deployment_revisions, app.deployment_operations, app.deployment_steps, app.deployment_ports CASCADE;'
    & $podman exec -e "PGPASSWORD=$($secrets['CARDO_DB_PASSWORD'])" cardo-postgres psql -U cardo -d cardo -c $sql 2>&1 | Out-Null
    $devStart = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{0}" -SkipDeps -SkipWebBuild -SkipBuild' -f (Join-Path $PSScriptRoot 'dev-start.ps1')
    Start-Process -FilePath 'powershell.exe' -ArgumentList $devStart -WorkingDirectory $repoRoot -WindowStyle Hidden `
        -RedirectStandardOutput (Join-Path $env:TEMP 'cardo-phase4-dev-start.log') `
        -RedirectStandardError (Join-Path $env:TEMP 'cardo-phase4-dev-start.err.log') | Out-Null
    $null = Wait-Until {
        try { (Invoke-WebRequest -UseBasicParsing -Uri "$PanelBase/health" -TimeoutSec 3).StatusCode -eq 200 } catch { $null }
    } 120 'Host 重启'
    $null = Wait-Until {
        try { (Invoke-WebRequest -UseBasicParsing -Uri "$IdpBase/health" -TimeoutSec 3).StatusCode -eq 200 } catch { $null }
    } 120 'IdP 重启'
}

Write-Host '==> 健康检查'
$health = Invoke-WebRequest -UseBasicParsing -Uri "$PanelBase/health" -TimeoutSec 10
Assert-Cardo ($health.StatusCode -eq 200) 'Host 健康检查'

Write-Host '==> break-glass'
$script:Panel = New-CardoHttpClient $PanelBase
Connect-BreakGlass $script:Panel

# ---------------------------------------------------------------- images
if (-not $SkipImages) {
    Write-Host '==> 构建 Agent / IdP 镜像'
    & $podman machine ssh -- "systemctl is-active podman.socket" | Out-Null
    Push-Location (Join-Path $repoRoot 'agent')
    try {
        $env:GOTOOLCHAIN = 'go1.25.5'
        & go build -o (Join-Path $repoRoot 'deploy\out\cardo-agent-linux-amd64') ./cmd/cardo-agent
        if ($LASTEXITCODE -ne 0) { throw '构建 Linux Agent 失败' }
    }
    finally { Pop-Location }
    & $podman build -t cardo-agent-node -f (Join-Path $repoRoot 'deploy\images\agent.Dockerfile') (Join-Path $repoRoot 'deploy\out') 2>&1 | Out-Null
    & dotnet publish (Join-Path $repoRoot 'src\Cardo.IdpHost\Cardo.IdpHost.csproj') -c Release -o (Join-Path $repoRoot 'deploy\out\idp') --disable-build-servers -v q -nologo 2>&1 | Out-Null
    & $podman build -t cardo/idp:dev -f (Join-Path $repoRoot 'deploy\images\idp.Dockerfile') (Join-Path $repoRoot 'deploy\out\idp') 2>&1 | Out-Null
}

# ---------------------------------------------------------------- node / approver
Write-Host '==> 节点 / Agent'
$node = Ensure-Node
Start-Agent $node.id
Write-Host '==> 审批人'
Ensure-Approver $script:Panel
$approverPanel = New-CardoHttpClient $PanelBase
$approverIdp = New-CardoHttpClient $IdpBase
$approver = Connect-CardoPanelSession $approverPanel $approverIdp $PanelBase $IdpBase $approverName $approverPassword
Assert-Cardo (($approver.permissions -contains 'apps.approve')) '审批人具备 apps.approve'

# ---------------------------------------------------------------- packages
Write-Host '==> 发布示例包'
$null = Publish-Package (Join-Path $repoRoot 'samples\app-packages\whoami-1.0.0.yaml')
$null = Publish-Package (Join-Path $repoRoot 'samples\app-packages\whoami-1.1.0.yaml')
$compose = [string](Get-Content -Raw -Encoding UTF8 (Join-Path $repoRoot 'samples\app-packages\compose-import.yaml'))
$composeResult = Invoke-Panel $script:Panel POST '/api/apps/packages/import/compose' @{ content = $compose }
Assert-Cardo ($composeResult.Status -eq 200 -and (($composeResult.Body | ConvertFrom-Json).errors.Count -eq 0)) 'Compose 导入预览'

$whoamiId = ((Invoke-Panel $script:Panel GET '/api/apps/packages?search=whoami').Body | ConvertFrom-Json).items[0].id
$v1 = Get-VersionId $whoamiId '1.0.1'
$v2 = Get-VersionId $whoamiId '1.1.1'
Assert-Cardo ([bool]$v1 -and [bool]$v2) 'whoami 两个版本可用'

# ---------------------------------------------------------------- whoami
Write-Host '==> whoami 部署 / 升级 / 回滚'
$body = @{
    name = "whoami-$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds())"
    packageVersionId = $v1; placementMode = 'node'; nodeId = $node.id; tags = $null
    config = @{}; secrets = @{}
    ports = @(@{ containerName = 'whoami'; portName = 'http'; hostPort = $hostPorts.whoami })
}
$created = Invoke-Panel $script:Panel POST '/api/apps/deployments' $body
Assert-Cardo ($created.Status -eq 200) '创建 whoami 部署' $created.Body
$deployment = $created.Body | ConvertFrom-Json
$detail = Wait-Operation $script:Panel $deployment.summary.id
Assert-Cardo ($detail.summary.status -eq 'running') 'whoami 运行中' $detail.summary
$response = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$($hostPorts.whoami)/" -TimeoutSec 10
Assert-Cardo ($response.Content -match 'cardo-demo') 'whoami HTTP 响应'

$upgrade = Invoke-Panel $script:Panel POST "/api/apps/deployments/$($deployment.summary.id)/operations" @{ action = 'upgrade'; packageVersionId = $v2 }
Assert-Cardo ($upgrade.Status -eq 200) '升级 whoami'
$detail = Wait-Operation $script:Panel $deployment.summary.id
Assert-Cardo ($detail.summary.appliedRevisionNumber -eq 2) '升级到修订 2' $detail.summary
$response = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$($hostPorts.whoami)/" -TimeoutSec 10
Assert-Cardo ($response.Content -match 'cardo-demo-v2') '升级后 HTTP 响应'

$revision1 = ($detail.revisions | Where-Object { $_.number -eq 1 }).id
$rollback = Invoke-Panel $script:Panel POST "/api/apps/deployments/$($deployment.summary.id)/operations" @{ action = 'rollback'; targetRevisionId = $revision1 }
Assert-Cardo ($rollback.Status -eq 200) '回滚 whoami'
$detail = Wait-Operation $script:Panel $deployment.summary.id
$response = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$($hostPorts.whoami)/" -TimeoutSec 10
Assert-Cardo ($response.Content -match 'cardo-demo') '回滚后 HTTP 响应'

foreach ($action in @('stop', 'start')) {
    $op = Invoke-Panel $script:Panel POST "/api/apps/deployments/$($deployment.summary.id)/operations" @{ action = $action }
    Assert-Cardo ($op.Status -eq 200) "$action whoami"
    $detail = Wait-Operation $script:Panel $deployment.summary.id
}
$check = Invoke-Panel $script:Panel POST "/api/apps/deployments/$($deployment.summary.id)/check" @{}
Assert-Cardo ($check.Status -eq 200 -and (($check.Body | ConvertFrom-Json).ok)) 'whoami 检查一致'

# port conflict
$conflictBody = $body.Clone()
$conflictBody.name = "whoami-conflict-$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds())"
$conflict = Invoke-Panel $script:Panel POST '/api/apps/deployments' $conflictBody
Assert-Cardo ($conflict.Status -eq 409 -and $conflict.Body -match 'port_conflict') '端口冲突返回 409' $conflict.Body

# ---------------------------------------------------------------- system apps
Write-Host '==> 系统应用部署与审批'
function Deploy-SystemApp([string]$Slug, [string]$Name, [string]$Version, $Config, $Secrets, $Ports) {
    $package = ((Invoke-Panel $script:Panel GET "/api/apps/packages?search=$Slug").Body | ConvertFrom-Json).items | Where-Object { $_.slug -eq $Slug } | Select-Object -First 1
    Assert-Cardo ([bool]$package) "找到包 $Slug"
    $versionId = Get-VersionId $package.id $Version
    Assert-Cardo ([bool]$versionId) "找到版本 $Slug $Version"
    $body = @{
        name = $Name; packageVersionId = $versionId; placementMode = 'node'; nodeId = $node.id; tags = $null
        config = $Config; secrets = $Secrets; ports = $Ports
    }
    $created = Invoke-Panel $script:Panel POST '/api/apps/deployments' $body
    Assert-Cardo ($created.Status -eq 200) "创建 $Name" $created.Body
    $createdDetail = $created.Body | ConvertFrom-Json
    Assert-Cardo ($createdDetail.summary.status -eq 'pending_approval') "$Name 进入待审批"
    $operation = $createdDetail.operations | Where-Object { $_.status -eq 'pending_approval' } | Select-Object -First 1
    Approve-Operation $approverPanel $operation.id
    $detail = Wait-Operation $script:Panel $createdDetail.summary.id 180
    Assert-Cardo ($detail.summary.status -eq 'running') "$Name 运行中" $detail.summary
    return $detail
}

$postgresSecrets = @{ password = 'accept-pg-pass' }
$postgresPorts = @(@{ containerName = 'postgres'; portName = 'postgres'; hostPort = $hostPorts.postgres })
$postgres = Deploy-SystemApp 'postgresql' 'accept-postgres' '0.1.0' @{} $postgresSecrets $postgresPorts

$redisSecrets = @{ password = 'accept-redis-pass' }
$redisPorts = @(@{ containerName = 'redis'; portName = 'redis'; hostPort = $hostPorts.redis })
$redis = Deploy-SystemApp 'redis' 'accept-redis' '0.1.0' @{} $redisSecrets $redisPorts

$apisixSecrets = @{ adminKey = 'accept-apisix-key' }
$apisixPorts = @(
    @{ containerName = 'apisix'; portName = 'http'; hostPort = $hostPorts.apisixHttp },
    @{ containerName = 'apisix'; portName = 'admin'; hostPort = $hostPorts.apisixAdmin }
)
$apisix = Deploy-SystemApp 'apisix' 'accept-apisix' '0.1.1' @{} $apisixSecrets $apisixPorts

$idpConfig = @{ issuer = "http://127.0.0.1:$($hostPorts.idp)" }
$idpSecrets = @{
    internalApiToken = $secrets['CARDO_IDP_INTERNAL_TOKEN']
    panelClientSecret = $secrets['CARDO_PANEL_CLIENT_SECRET']
    postgresConnectionString = 'Host=accept-postgres-postgres;Port=5432;Database=cardo_idp;Username=cardo;Password=accept-pg-pass'
    redisConnectionString = 'accept-redis-redis:6379,password=accept-redis-pass,abortConnect=false'
}
$idpPorts = @(@{ containerName = 'idp'; portName = 'http'; hostPort = $hostPorts.idp })
$idp = Deploy-SystemApp 'cardo-idp' 'accept-idp' '0.1.2' $idpConfig $idpSecrets $idpPorts

# ---------------------------------------------------------------- runtime assertions
Write-Host '==> 运行时断言'
$pgContainer = ($postgres.lastCheck.containers | Where-Object { $_.name -match 'postgres' } | Select-Object -First 1).containerId
$redisContainer = ($redis.lastCheck.containers | Where-Object { $_.name -match 'redis' } | Select-Object -First 1).containerId
$pg = (& $podman exec $pgContainer pg_isready -h accept-postgres-postgres -p 5432 2>&1) -join "`n"
Assert-Cardo ($pg -match 'accepting connections') 'PostgreSQL 就绪' $pg
$redisPing = (& $podman exec $redisContainer redis-cli --no-auth-warning -a accept-redis-pass ping 2>&1) -join "`n"
Assert-Cardo ($redisPing -match 'PONG') 'Redis PING' $redisPing
$admin = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$($hostPorts.apisixAdmin)/apisix/admin/routes" -Headers @{ 'X-API-KEY' = 'accept-apisix-key' } -TimeoutSec 10
Assert-Cardo ($admin.StatusCode -eq 200) 'APISIX Admin 200'
$idpHealth = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$($hostPorts.idp)/health" -TimeoutSec 10
Assert-Cardo ($idpHealth.StatusCode -eq 200) 'Cardo IdP /health 200'

# ---------------------------------------------------------------- maintenance / cleanup
$update = @{
    name = $node.name; hostname = $node.hostname; displayAddress = $node.displayAddress; environmentId = $node.environmentId
    tags = $node.tags; readOnly = $node.readOnly; maintenanceMode = $true; filesEnabled = $node.filesEnabled
    terminalEnabled = $node.terminalEnabled; approvalActions = $node.approvalActions; status = $node.status
}
$maintained = Invoke-Panel $script:Panel PUT "/api/servers/$($node.id)" $update
Assert-Cardo ($maintained.Status -eq 200) '节点进入维护状态'
$blocked = Invoke-Panel $script:Panel POST '/api/apps/deployments' $conflictBody
Assert-Cardo ($blocked.Status -eq 409) '维护节点拒绝新部署' $blocked.Body
$update.maintenanceMode = $false
$null = Invoke-Panel $script:Panel PUT "/api/servers/$($node.id)" $update

Write-Host ''
Write-Host 'Phase 4 acceptance completed.'
Write-Host "  whoami      http://127.0.0.1:$($hostPorts.whoami)/"
Write-Host "  APISIX      http://127.0.0.1:$($hostPorts.apisixHttp)/ (Admin $($hostPorts.apisixAdmin))"
Write-Host "  Cardo IdP   http://127.0.0.1:$($hostPorts.idp)/health"
Write-Host "  Panel       $PanelBase/apps"
