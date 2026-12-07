param(
    [switch]$SkipDeps,
    [switch]$SkipWebBuild,
    [switch]$SkipBuild,
    [switch]$Fast,
    [switch]$Restart,
    [int]$PostgresPort = 5432
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

# 日常重启：不碰容器、不重建门户，只增量构建 Host/IdP。
if ($Fast) {
    $SkipDeps = $true
    $SkipWebBuild = $true
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$shellExe = (Get-Process -Id $PID).Path
$logDir = Join-Path $env:TEMP 'cardo-dev'
$statePath = Join-Path $logDir 'state.json'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null

function Test-Port([int]$Port) {
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $client.Connect('127.0.0.1', $Port)
        return $true
    }
    catch {
        return $false
    }
    finally {
        $client.Dispose()
    }
}

function Wait-Port([int]$Port, [int]$Seconds, [string]$Name) {
    for ($i = 0; $i -lt $Seconds; $i++) {
        if (Test-Port $Port) {
            return
        }

        Start-Sleep -Seconds 1
    }

    throw "$Name did not listen on port $Port within $Seconds seconds."
}

function Wait-Health([string]$Url, [int]$Seconds, [string]$LogPath) {
    for ($i = 0; $i -lt $Seconds; $i++) {
        try {
            $response = Invoke-WebRequest -UseBasicParsing -TimeoutSec 3 -Uri $Url
            if ($response.StatusCode -eq 200) {
                return
            }
        }
        catch {
            # keep waiting
        }

        Start-Sleep -Seconds 1
    }

    if (Test-Path $LogPath) {
        Write-Host "--- last 20 log lines: $LogPath ---"
        Get-Content $LogPath -Tail 20
    }

    throw "Health check failed: $Url"
}

if ($Restart) {
    Write-Host '==> Stopping existing Cardo apps (-Restart)'
    & $shellExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'dev-stop.ps1')
}

if (-not $SkipDeps) {
    Write-Host '==> Starting container dependencies (dev-up.ps1)'
    & $shellExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'dev-up.ps1') -PostgresPort $PostgresPort
    if ($LASTEXITCODE -ne 0) {
        throw "dev-up.ps1 failed with exit code $LASTEXITCODE."
    }
}
else {
    Write-Host '==> Skipping container dependencies (-SkipDeps)'
}

if (-not $SkipWebBuild) {
    Write-Host '==> Building web (npm run build)'
    $npm = Get-Command npm.cmd -ErrorAction SilentlyContinue
    if (-not $npm) {
        throw 'npm.cmd not found. Install Node.js or pass -SkipWebBuild.'
    }

    Push-Location (Join-Path $repoRoot 'web')
    try {
        & $npm.Source run build
        if ($LASTEXITCODE -ne 0) {
            throw "npm run build failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        Pop-Location
    }
}
else {
    Write-Host '==> Skipping web build (-SkipWebBuild)'
}

if (-not $SkipBuild) {
    if ($Fast) {
        Write-Host '==> Building Host and IdP only (-Fast)'
        & dotnet build (Join-Path $repoRoot 'src\Cardo.Host\Cardo.Host.csproj') --nologo --disable-build-servers
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet build (Host) failed with exit code $LASTEXITCODE."
        }

        & dotnet build (Join-Path $repoRoot 'src\Cardo.IdpHost\Cardo.IdpHost.csproj') --nologo --disable-build-servers
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet build (IdP) failed with exit code $LASTEXITCODE."
        }
    }
    else {
        Write-Host '==> Building .NET solution'
        & dotnet build (Join-Path $repoRoot 'Cardo.slnx') --nologo --disable-build-servers
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet build failed with exit code $LASTEXITCODE."
        }
    }
}
else {
    Write-Host '==> Skipping .NET build (-SkipBuild)'
}

$hostExe = Join-Path $repoRoot 'src\Cardo.Host\bin\Debug\net10.0\Cardo.Host.exe'

if (-not (Test-Path $hostExe)) {
    throw "Missing executable: $hostExe. Run without -SkipBuild."
}

$state = @{ host = $null; idp = $null }
if (Test-Path $statePath) {
    try {
        $previous = Get-Content $statePath -Raw | ConvertFrom-Json
        $state.host = $previous.host
        $state.idp = $previous.idp
    }
    catch {
        # ignore a broken state file
    }
}

# --- 本地密钥与 Data Protection（deploy/secrets，已 gitignore）---
. (Join-Path $PSScriptRoot 'lib\DevSecrets.ps1')
$secrets = Initialize-CardoDevSecrets -RepoRoot $repoRoot
$env:ConnectionStrings__Default = Get-CardoConnectionString -Secrets $secrets -Port $PostgresPort
$env:ConnectionStrings__Idp = Get-CardoConnectionString -Secrets $secrets -Port $PostgresPort -Database 'cardo_idp'
$env:DataProtection__KeysPath = $secrets['CARDO_KEYS_PATH']
$env:DataProtection__CertificatePath = $secrets['CARDO_DP_CERT_PATH']
$env:DataProtection__CertificatePassword = $secrets['CARDO_DP_CERT_PASSWORD']
$env:Gateway__Apisix__AdminKey = $secrets['CARDO_ADMIN_KEY']
# cardo-auth 编译参数：Redis 走容器网络，IdP 由 APISIX 通过 cardo-host 访问宿主机。
$env:Gateway__CardoAuth__Redis__Host = 'redis'
$env:Gateway__CardoAuth__Redis__Port = '6379'
$env:Gateway__CardoAuth__Redis__Password = $secrets['CARDO_REDIS_PASSWORD']
$env:Gateway__CardoAuth__ResolveUrl = 'http://cardo-host:5081/api/internal/tokens/resolve'
$env:Gateway__CardoAuth__ServiceToken = $secrets['CARDO_IDP_INTERNAL_TOKEN']
# 网关日志：APISIX 写容器内 clickhouse，控制面经宿主回环查询。
$env:Gateway__LogPipeline__SinkUrl = 'http://clickhouse:8123'
$env:Gateway__LogPipeline__Password = $secrets['CARDO_CLICKHOUSE_PASSWORD']
$env:Observability__LogStore__Url = 'http://127.0.0.1:18123'
$env:Observability__LogStore__Password = $secrets['CARDO_CLICKHOUSE_PASSWORD']
$env:Server__Telemetry__ClickHouse__Password = $secrets['CARDO_CLICKHOUSE_PASSWORD']
$env:TokenMapping__ConnectionString = "127.0.0.1:6379,password=$($secrets['CARDO_REDIS_PASSWORD']),abortConnect=false"
# 容器里的 APISIX 需要访问宿主机 IdP；只在本机开发时监听所有网卡。
$env:Idp__ListenAddress = '0.0.0.0'
$env:Idp__Issuer = 'http://localhost:5081'
$env:Idp__InternalApiToken = $secrets['CARDO_IDP_INTERNAL_TOKEN']
$env:Idp__Panel__ClientSecret = $secrets['CARDO_PANEL_CLIENT_SECRET']
$env:Panel__Oidc__ClientSecret = $secrets['CARDO_PANEL_CLIENT_SECRET']
$env:Panel__BreakGlassInitialPassword = $secrets['CARDO_BREAK_GLASS_PASSWORD']
$env:Panel__PublicBaseUrl = 'http://localhost:5080'
# 本地使用已有 Data Protection 证书作为代理监听 TLS 证书；生产必须换成专用证书。
$env:Platform__AgentCertificatePath = $secrets['CARDO_DP_CERT_PATH']
$env:Platform__AgentCertificatePassword = $secrets['CARDO_DP_CERT_PASSWORD']
# 本机演示容器需要经 host.containers.internal 访问 5443；生产保持回环监听。
$env:Platform__AgentListenAddress = '0.0.0.0'
# 本地单管理员演示：关闭签名强制与双人审批；生产保持 appsettings.json 的 true。
$env:Gateway__PluginPackages__RequireSignature = 'false'
$env:Gateway__PluginPackages__RequireDualApproval = 'false'

# Host 必须先启动：它创建/加载密钥环，IdP 随后复用同一份密钥。
if (Test-Port 5080) {
    Write-Host '==> Control panel already listens on 5080, leaving it running.'
}
else {
    Write-Host '==> Starting control panel on 5080'
    $hostProcess = Start-Process -FilePath $hostExe `
        -WorkingDirectory (Join-Path $repoRoot 'src\Cardo.Host') `
        -RedirectStandardOutput (Join-Path $logDir 'host.log') `
        -RedirectStandardError (Join-Path $logDir 'host.err.log') `
        -WindowStyle Hidden -PassThru
    $state.host = $hostProcess.Id
    Wait-Health 'http://localhost:5080/health' 120 (Join-Path $logDir 'host.log')
}

$idpExe = Join-Path $repoRoot 'src\Cardo.IdpHost\bin\Debug\net10.0\Cardo.IdpHost.exe'
if (-not (Test-Path $idpExe)) {
    throw "Missing executable: $idpExe. Run without -SkipBuild."
}

if (Test-Port 5081) {
    Write-Host '==> IdP already listens on 5081, leaving it running.'
}
else {
    Write-Host '==> Starting Cardo IdP on 5081'
    $idpProcess = Start-Process -FilePath $idpExe `
        -WorkingDirectory (Join-Path $repoRoot 'src\Cardo.IdpHost') `
        -RedirectStandardOutput (Join-Path $logDir 'idp.log') `
        -RedirectStandardError (Join-Path $logDir 'idp.err.log') `
        -WindowStyle Hidden -PassThru
    $state.idp = $idpProcess.Id
    Wait-Health 'http://localhost:5081/health' 120 (Join-Path $logDir 'idp.log')
}

$state | ConvertTo-Json | Set-Content -Path $statePath -Encoding UTF8

Write-Host ''
Write-Host 'Cardo local environment is ready.'
Write-Host '  Control panel   http://localhost:5080'
Write-Host '  Cardo IdP       http://localhost:5081（监听 0.0.0.0，供容器内 APISIX 回源）'
Write-Host '  Gateway auth    cardo-auth：Redis 映射 + IdP resolve 兜底'
Write-Host '  Setup           http://localhost:5080/api/setup/status （首次需完成初始化）'
Write-Host '  Admin login     OIDC 登录；演示口令见 deploy/secrets/dev.env: CARDO_DEMO_PASSWORD'
Write-Host '  Break-glass     deploy/secrets/dev.env: CARDO_BREAK_GLASS_PASSWORD'
Write-Host '  Mailpit         http://127.0.0.1:8025'
Write-Host '  APISIX A        http://127.0.0.1:9080 (Admin 9180)'
Write-Host '  APISIX B        http://127.0.0.1:9081 (Admin 9181)'
Write-Host "  Logs            $logDir"
Write-Host '  Stop apps       powershell -ExecutionPolicy Bypass -File tools/dev-stop.ps1'
Write-Host '  Stop all        powershell -ExecutionPolicy Bypass -File tools/dev-stop.ps1 -IncludeContainers'
