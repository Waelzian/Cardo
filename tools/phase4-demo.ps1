<#
.SYNOPSIS
  阶段 4 本机演示环境：PostgreSQL、Mailpit、平台 Host、受保护 API、上游 echo。

.DESCRIPTION
  默认先停止上一次由本脚本启动的进程，再启动依赖容器、构建并启动三个 .NET 进程。
  宿主运行时锁 bin，因此构建前必须先停 Host。日志写入 %TEMP%\mc609-phase4-demo\。

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools/phase4-demo.ps1
  powershell -ExecutionPolicy Bypass -File tools/phase4-demo.ps1 -Stop
#>
param(
    [switch]$Stop,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$statePath = Join-Path $env:TEMP 'mc609-phase4-demo.json'
$logDir = Join-Path $env:TEMP 'mc609-phase4-demo'

function Stop-RecordedProcesses {
    if (-not (Test-Path $statePath)) {
        return
    }

    $state = Get-Content $statePath -Raw | ConvertFrom-Json
    foreach ($entry in $state.processes) {
        $process = Get-Process -Id $entry.id -ErrorAction SilentlyContinue
        if ($null -ne $process) {
            # PID 可能被无关进程复用：核对进程名与启动时间，不匹配则跳过。
            $nameMatches = $process.ProcessName -in @('dotnet', 'dotnet.exe')
            $timeMatches = $true
            if ($entry.startTime) {
                $recorded = [datetime]::Parse($entry.startTime).ToUniversalTime()
                $timeMatches = [math]::Abs(
                    ($process.StartTime.ToUniversalTime() - $recorded).TotalSeconds) -le 2
            }

            if (-not ($nameMatches -and $timeMatches)) {
                Write-Host "PID $($entry.id) 已被其他进程复用，跳过停止（$($entry.name) 的记录已过期）。" `
                    -ForegroundColor Yellow
                continue
            }

            Write-Host "停止 $($entry.name)（PID $($entry.id)）..."
            Stop-Process -Id $entry.id -Force -ErrorAction SilentlyContinue
        }
    }

    Remove-Item $statePath -Force -ErrorAction SilentlyContinue
}

function Wait-Health {
    param(
        [string]$Name,
        [string]$Url,
        [int]$Seconds = 90
    )

    for ($i = 0; $i -lt $Seconds; $i++) {
        try {
            $response = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 2
            if ($response.StatusCode -ge 200 -and $response.StatusCode -lt 300) {
                Write-Host "$Name 已就绪：$Url" -ForegroundColor Green
                return
            }
        }
        catch {
            # 启动期间连接失败是预期情况。
        }

        Start-Sleep -Seconds 1
    }

    throw "$Name 启动超时：$Url"
}

function Start-DemoProcess {
    param(
        [string]$Name,
        [string[]]$Arguments,
        [string]$LogName
    )

    $stdout = Join-Path $logDir "$LogName.out.log"
    $stderr = Join-Path $logDir "$LogName.err.log"
    $process = Start-Process -FilePath 'dotnet' -ArgumentList $Arguments `
        -WorkingDirectory $root -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr

    return [pscustomobject]@{
        name      = $Name
        id        = $process.Id
        log       = $stdout
        startTime = $process.StartTime.ToUniversalTime().ToString('o')
    }
}

if ($Stop) {
    Stop-RecordedProcesses
    Write-Host '阶段 4 演示进程已停止。'
    return
}

Stop-RecordedProcesses
New-Item -ItemType Directory -Force -Path $logDir | Out-Null

& (Join-Path $PSScriptRoot 'dev-up.ps1')

if (-not $NoBuild) {
    Write-Host '构建解决方案...'
    & dotnet build (Join-Path $root 'Mc609.slnx')
    if ($LASTEXITCODE -ne 0) {
        throw ('构建失败，请先解决编译错误。' +
            '若错误为 MSB3027/MSB3021（文件被占用），宿主可能仍在运行：' +
            '先执行 tools/phase4-demo.ps1 -Stop 或手动结束 dotnet 进程后再构建。')
    }
}

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$processes = @()

$processes += Start-DemoProcess -Name 'platform' -LogName 'platform' -Arguments @(
    'run', '--project', 'src/Mc609.Host', '--no-build', '--no-launch-profile'
)
$processes += Start-DemoProcess -Name 'protected-api' -LogName 'protected-api' -Arguments @(
    'run', '--project', 'samples/protected-api', '--no-build'
)
$processes += Start-DemoProcess -Name 'upstream-echo' -LogName 'upstream-echo' -Arguments @(
    'run', '--project', 'samples/upstream-echo', '--no-build'
)

[pscustomobject]@{
    startedAt = (Get-Date).ToString('o')
    logDir    = $logDir
    processes = $processes
} | ConvertTo-Json -Depth 4 | Set-Content $statePath -Encoding UTF8

Wait-Health -Name '平台 Host' -Url 'http://localhost:5080/health'
Wait-Health -Name '受保护 API' -Url 'http://localhost:5090/health'
Wait-Health -Name '上游 echo' -Url 'http://localhost:5091/health'

Write-Host ''
Write-Host '阶段 4 演示环境已就绪：' -ForegroundColor Green
Write-Host '  平台 / 控制台      http://localhost:5080'
Write-Host '  网关（业务流量）    http://localhost:5081'
Write-Host '  受保护 API          http://localhost:5090'
Write-Host '  上游 echo           http://localhost:5091'
Write-Host '  Mailpit             http://127.0.0.1:8025'
Write-Host ''
Write-Host '演示路由建议（在控制台创建）：'
Write-Host '  资源 orders + Scope orders.read；设备客户端允许该资源与 Scope。'
Write-Host '  集群 orders-local → http://localhost:5090；echo-local → http://localhost:5091。'
Write-Host '  业务应用 orders：'
Write-Host '    orders-api   bearer  前缀 /apps/orders       资源 orders，Scope orders.read'
Write-Host '    orders-echo  bearer  前缀 /apps/orders-echo  资源 orders，Scope orders.read'
Write-Host '  业务应用 echo：'
Write-Host '    echo-session       session  前缀 /apps/echo-session'
Write-Host '    echo-public        public   前缀 /apps/echo-public'
Write-Host '    echo-public-keep   public   前缀 /apps/echo-public-keep（不剥离 Authorization）'
Write-Host ''
Write-Host '取 opaque 令牌：'
Write-Host '  powershell -ExecutionPolicy Bypass -File samples/device-client.ps1 `'
Write-Host '    -ClientId demo-device -Scope "openid profile email orders.read offline_access" `'
Write-Host '    -Resource urn:mc609:resource:orders'
Write-Host ''
Write-Host "日志目录：$logDir"
Write-Host '停止演示环境：powershell -ExecutionPolicy Bypass -File tools/phase4-demo.ps1 -Stop'
