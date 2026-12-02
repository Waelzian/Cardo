param(
    [string]$BaseUrl = 'http://127.0.0.1:5080',
    [string]$PanelUrl = 'https://host.containers.internal:5443',
    [string]$UserName = 'admin',
    [string]$Password = 'CardoDemo!2026',
    [string]$ServerName = 'cardo-demo-server',
    [string]$Image = 'docker.io/library/alpine:3.20',
    [string]$Token = '',
    [string]$ServerCertSha256 = '',
    [switch]$Recreate,
    [switch]$Reset
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$containerName = 'cardo-demo-server'
$agentVolume = 'cardo-demo-agent'
$dataVolume = 'cardo-demo-data'
$agentDir = Join-Path $repoRoot 'agent'
$linuxBinary = Join-Path $agentDir 'bin\linux-amd64\cardo-agent'

$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    $podmanCommand = Get-Command podman -ErrorAction SilentlyContinue
    if ($podmanCommand) {
        $podman = $podmanCommand.Source
    }
}
if (-not $podman) {
    throw '未找到 Podman。请先安装 Podman Desktop。'
}

function Test-ContainerExists([string]$Name) {
    (& $podman ps -a --filter "name=^$Name$" --format '{{.Names}}') -contains $Name
}

function Test-ContainerRunning([string]$Name) {
    (& $podman ps --filter "name=^$Name$" --format '{{.Names}}') -contains $Name
}

# ---------------------------------------------------------------- Podman
$machineRunning = (& $podman machine list --format '{{.Running}}' 2>$null) -contains 'true'
if (-not $machineRunning) {
    Write-Host '启动 Podman 机器...'
    & $podman machine start | Out-Null
}

if ($Reset) {
    Write-Host '清理演示容器与卷 ...'
    & $podman rm -f $containerName 2>$null | Out-Null
    & $podman volume rm -f $agentVolume $dataVolume 2>$null | Out-Null
}

if ((Test-ContainerExists $containerName) -and -not $Recreate) {
    if (-not (Test-ContainerRunning $containerName)) {
        & $podman start $containerName | Out-Null
    }
    Write-Host "复用已有演示容器 $containerName。"
    & $podman ps --filter "name=^$containerName$" --format '{{.Names}}  {{.Status}}'
    Write-Host "查看代理日志：& '$podman' logs -f $containerName"
    exit 0
}

$sha = $ServerCertSha256
if ($Token -and $sha) {
    Write-Host '=== 1/4 使用传入的入网凭据（跳过面板登录） ==='
}
else {
    Write-Host '=== 1/4 登录面板并准备服务器记录 ==='
    $session = New-Object Microsoft.PowerShell.Commands.WebRequestSession
    . (Join-Path $PSScriptRoot 'lib\DevSession.ps1')
    Connect-CardoSession -Session $session -BaseUrl $BaseUrl -UserName $UserName -Password $Password | Out-Null

    function Invoke-Cardo {
        param([string]$Method, [string]$Path, $Body)

        $params = @{
            Uri         = "$BaseUrl$Path"
            Method      = $Method
            WebSession  = $session
            Headers     = @{ 'X-Requested-With' = 'cardo-console' }
            ContentType = 'application/json'
        }

        if ($null -ne $Body) {
            $params.Body = ($Body | ConvertTo-Json -Depth 8)
        }

        return Invoke-RestMethod @params
    }

    $servers = Invoke-Cardo GET '/api/servers'
    $server = $servers.items | Where-Object { $_.name -eq $ServerName } | Select-Object -First 1

    if (-not $server) {
        $server = Invoke-Cardo POST '/api/servers' @{
            name            = $ServerName
            hostname        = $ServerName
            displayAddress  = '127.0.0.1'
            environmentId   = $null
            tags            = @('demo', 'server')
            readOnly        = $false
            filesEnabled    = $true
            terminalEnabled = $true
            approvalActions = @('service.stop', 'container.stop')
        }
        Write-Host "已注册服务器 $ServerName（$($server.id)）"
    }
    else {
        Write-Host "复用服务器 $ServerName（$($server.id)）"
    }

    if (-not $Token) {
        Write-Host '签发一次性入网 token（需要 MFA 再认证）...'
        try {
            $issued = Invoke-Cardo POST "/api/servers/$($server.id)/enrollment-tokens"
            $Token = $issued.token
            if (-not $sha) {
                $sha = $issued.serverCertificateSha256
            }
        }
        catch {
            throw @"
签发入网 token 失败：$($_.Exception.Message)
该端点需要 MFA 再认证。请在面板 /servers 页面生成入网命令，然后重试：
  tools/server-agent-demo.ps1 -Token <token> -ServerCertSha256 <sha256>
"@
        }
    }
}

if (-not $sha) {
    throw '缺少面板证书 SHA-256 指纹；请通过 -ServerCertSha256 传入（面板入网命令中已包含）。'
}

Write-Host '=== 2/4 交叉编译 Linux 版 cardo-agent ==='
$outputDir = Split-Path -Parent $linuxBinary
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

$previous = @{
    GOOS        = $env:GOOS
    GOARCH      = $env:GOARCH
    CGO_ENABLED = $env:CGO_ENABLED
    GOTOOLCHAIN = $env:GOTOOLCHAIN
}

try {
    $env:GOOS = 'linux'
    $env:GOARCH = 'amd64'
    $env:CGO_ENABLED = '0'
    if (-not $env:GOTOOLCHAIN) {
        $env:GOTOOLCHAIN = 'go1.25.5'
    }

    Push-Location $agentDir
    try {
        & go build -o $linuxBinary ./cmd/cardo-agent
        if ($LASTEXITCODE -ne 0) {
            throw "go build 失败，退出码 $LASTEXITCODE"
        }
    }
    finally {
        Pop-Location
    }
}
finally {
    $env:GOOS = $previous.GOOS
    $env:GOARCH = $previous.GOARCH
    $env:CGO_ENABLED = $previous.CGO_ENABLED
    $env:GOTOOLCHAIN = $previous.GOTOOLCHAIN
}
Write-Host "已生成 $linuxBinary"

Write-Host '=== 3/4 创建受管演示容器 ==='
# 卷已存在时 podman 会写 stderr；在 Stop 模式下会被当作终止错误，这里临时降级。
$previousErrorAction = $ErrorActionPreference
$ErrorActionPreference = 'SilentlyContinue'
& $podman volume create $agentVolume | Out-Null
& $podman volume create $dataVolume | Out-Null
$ErrorActionPreference = $previousErrorAction
if (Test-ContainerExists $containerName) {
    & $podman rm -f $containerName | Out-Null
}

& $podman create --name $containerName `
    --add-host host.containers.internal:host-gateway `
    -v "${agentVolume}:/var/lib/cardo-agent" `
    -v "${dataVolume}:/srv/cardo-demo" `
    -e "CARDO_PANEL=$PanelUrl" `
    -e "CARDO_TOKEN=$Token" `
    -e "CARDO_SHA=$sha" `
    -e "CARDO_NAME=$ServerName" `
    -e "CARDO_FILES_ROOTS=/srv/cardo-demo" `
    -e "CARDO_REPORT_INTERVAL=$($env:CARDO_REPORT_INTERVAL)" `
    $Image `
    /bin/sh -c 'set -e; mkdir -p /srv/cardo-demo; chmod +x /usr/local/bin/cardo-agent; if [ ! -f /var/lib/cardo-agent/agent.json ]; then /usr/local/bin/cardo-agent enroll --role server --panel "$CARDO_PANEL" --token "$CARDO_TOKEN" --name "$CARDO_NAME" --server-cert-sha256 "$CARDO_SHA" --data-dir /var/lib/cardo-agent; fi; exec /usr/local/bin/cardo-agent run --data-dir /var/lib/cardo-agent' | Out-Null

& $podman cp $linuxBinary "${containerName}:/usr/local/bin/cardo-agent"
& $podman start $containerName | Out-Null

Write-Host '=== 4/4 等待入网与首次上报 ==='
Start-Sleep -Seconds 5
& $podman ps --filter "name=^$containerName$" --format '{{.Names}}  {{.Status}}'
& $podman logs --tail 20 $containerName

Write-Host ''
Write-Host "演示容器已启动。面板 /servers 中的 $ServerName 约 15 秒内应显示在线。"
Write-Host "测试目录为卷 $dataVolume（容器内 /srv/cardo-demo），可在 Files 页签上传与下载。"
Write-Host "查看日志：& '$podman' logs -f $containerName"
Write-Host "重建并重新入网：tools/server-agent-demo.ps1 -Recreate -Reset"
