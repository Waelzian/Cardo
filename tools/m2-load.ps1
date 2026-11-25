param(
    [ValidateSet('public', 'bearer', 'failover', 'all')]
    [string]$Segment = 'all',
    [string]$BaseUrl = 'http://cardo-haproxy:9088',
    [string]$Token = $env:CARDO_M2_TOKEN,
    [string]$RoutePath = '/shared/ping',
    [string]$BearerPath = '/orders',
    [string]$BearerBaseUrl = '',
    [string]$BearerHeaders = '',
    [string]$Duration = '60s'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    throw "未找到 Podman：$podman"
}

$k6Image = 'docker.io/grafana/k6:0.54.0'

function Invoke-K6 {
    param([string]$Script, [hashtable]$Environment)

    $scriptPath = Join-Path $repoRoot "deploy\k6\$Script"
    $envArgs = @()
    foreach ($pair in $Environment.GetEnumerator()) {
        $envArgs += @('-e', "$($pair.Key)=$($pair.Value)")
    }

    Write-Host "运行 $Script ..."
    # 显式 UTF8：Windows PowerShell 默认按 ANSI 读取无 BOM 文件，会把中文注释解码坏。
    Get-Content -Raw -Encoding UTF8 $scriptPath | & $podman run --rm -i `
        --network cardo `
        @envArgs `
        $k6Image run -
}

$common = @{
    BASE_URL   = $BaseUrl
    DURATION   = $Duration
}

if ($Segment -in @('public', 'all')) {
    Invoke-K6 -Script 'public.js' -Environment ($common + @{ RATE = '5000'; ROUTE_PATH = $RoutePath })
}

if ($Segment -in @('bearer', 'all')) {
    if (-not $Token) {
        throw 'bearer 段需要 -Token 或环境变量 CARDO_M2_TOKEN（先运行 tools/m2-seed-token.ps1）。'
    }

    $bearerEnv = @{
        RATE       = '1500'
        ROUTE_PATH = $BearerPath
        TOKEN      = $Token
    }

    if ($BearerBaseUrl) {
        $bearerEnv['BASE_URL'] = $BearerBaseUrl
    }

    if ($BearerHeaders) {
        $bearerEnv['EXTRA_HEADERS'] = $BearerHeaders
    }

    Invoke-K6 -Script 'bearer.js' -Environment ($common + $bearerEnv)
}

if ($Segment -in @('failover', 'all')) {
    $job = Start-Job -ScriptBlock {
        param($podman)
        Start-Sleep -Seconds 15
        Write-Output '停止 cardo-apisix，观察 10 秒切换窗口...'
        & $podman stop cardo-apisix | Out-Null
        Start-Sleep -Seconds 15
        & $podman start cardo-apisix | Out-Null
        Write-Output 'cardo-apisix 已恢复。'
    } -ArgumentList $podman

    try {
        Invoke-K6 -Script 'failover.js' -Environment ($common + @{
            RATE       = '2000'
            ROUTE_PATH = $RoutePath
        })
    }
    finally {
        Receive-Job -Job $job -Wait | Write-Host
        Remove-Job -Job $job -Force
    }
}

Write-Host '压测结束。把 k6 汇总与 M2-验收 的目标对比；未达标时先记录实测，再调整容量后重测。'
