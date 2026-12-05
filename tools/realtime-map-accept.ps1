# 实时请求大屏验收：GeoIP、零订阅者不查询、SSE 合成流量。
# 只读面板与 ClickHouse；合成行使用 gateway_id=realtime-map-accept，测试后删除。
# 不会注销会话、不修改网关配置、不删除真实网关日志。
param(
    [string]$PanelBase = 'http://localhost:5080'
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
$panelCookie = $null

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

    $script:panelCookie = $match.Groups[1].Value
    $cookie = New-Object System.Net.Cookie('cardo.panel', $script:panelCookie, '/', ([Uri]$PanelBase).Host)
    $cookie.Secure = $false
    $session.Cookies.Add($cookie)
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

function Get-Status {
    Invoke-Cardo GET '/api/observability/realtime-map/status'
}

function Get-SseFrames {
    param([string]$Text)

    $frames = @()
    foreach ($line in ($Text -split "\r?\n")) {
        if ($line -match '^data:\s*(.+)$') {
            try {
                $frames += ($Matches[1] | ConvertFrom-Json)
            }
            catch {
                # 忽略无法解析的行，后面的断言会给出明确失败。
            }
        }
    }

    return $frames
}

function Clear-SyntheticRows {
    Invoke-ClickHouse "ALTER TABLE cardo.gateway_access_stream DELETE WHERE gateway_id = 'realtime-map-accept'" | Out-Null
}

Write-Host '检查控制面...'
try {
    Invoke-WebRequest -UseBasicParsing -TimeoutSec 3 -Uri "$PanelBase/health" | Out-Null
}
catch {
    throw "无法连接 $PanelBase；请先运行 tools/dev-up.ps1 与 tools/dev-start.ps1，并确认控制面已重启。"
}

Write-Host '检查 ClickHouse 流表...'
$tableExists = Invoke-ClickHouse 'EXISTS TABLE cardo.gateway_access_stream'
if ($tableExists -ne '1') {
    throw 'ClickHouse 流表 cardo.gateway_access_stream 不存在；请先运行 tools/dev-up.ps1。'
}

Write-Host '登录面板（break-glass）...'
Connect-BreakGlass

Write-Host '检查 GeoIP 与实时链路状态...'
try {
    $status = Get-Status
}
catch {
    throw "读取实时大屏状态失败：$($_.Exception.Message)。控制面可能还是旧进程，请先 tools/dev-stop.ps1 再 tools/dev-start.ps1。"
}

Assert-Cardo ($status.enabled -eq $true) '实时大屏已启用'
Assert-Cardo ($status.geo.available -eq $true) 'GeoIP 数据已加载' $status.geo

Write-Host '校验 GeoIP 解析（国内 IPv4 / 海外 IPv4 / IPv6 / 内网）...'
$resolved = Invoke-Cardo POST '/api/observability/realtime-map/resolve' @{
    ips = @('223.5.5.5', '8.8.8.8', '2001:4860:4860::8888', '127.0.0.1', '10.0.0.1')
}

$byIp = @{}
foreach ($item in $resolved.items) {
    $byIp[$item.ip] = $item.result
}

$cn = $byIp['223.5.5.5']
Assert-Cardo ($cn.countryCode -eq 'CN') '国内 IPv4 识别为中国' $cn
Assert-Cardo ($cn.label -like '中国*') '国内 IPv4 返回中文地名' $cn
Assert-Cardo ($null -ne $cn.longitude -and $null -ne $cn.latitude) '国内 IPv4 有落点坐标' $cn

$us = $byIp['8.8.8.8']
Assert-Cardo ($us.countryCode -eq 'US') '海外 IPv4 识别为美国' $us
Assert-Cardo ($us.source -eq 'geolite2') '海外 IPv4 走 GeoLite2' $us
Assert-Cardo ($null -ne $us.longitude -and $null -ne $us.latitude) '海外 IPv4 有落点坐标' $us

$v6 = $byIp['2001:4860:4860::8888']
Assert-Cardo ($v6.source -eq 'geolite2') 'IPv6 走 GeoLite2' $v6
Assert-Cardo ($null -ne $v6.longitude -and $null -ne $v6.latitude) 'IPv6 有落点坐标' $v6

Assert-Cardo ($byIp['127.0.0.1'].isPrivate -eq $true) '回环地址标记为内网'
Assert-Cardo ($byIp['10.0.0.1'].isPrivate -eq $true) '私网地址标记为内网'

Write-Host '检查零订阅者时后台不再查询...'
$before = Get-Status
if ($before.subscribers -ne 0) {
    throw "当前有 $($before.subscribers) 个大屏订阅者；请先关闭所有实时大屏标签页后重试。"
}

Start-Sleep -Seconds 4
$after = Get-Status
Assert-Cardo ($after.subscribers -eq 0) '没有活跃订阅者'
Assert-Cardo ($after.ticks -eq $before.ticks) '订阅者为 0 时 tick 不增长'
Assert-Cardo ($after.lastTickAt -eq $before.lastTickAt) '订阅者为 0 时没有新的聚合查询'

Write-Host '写入合成流量并读取 SSE...'
Clear-SyntheticRows

$rows = @(
    @{ ip = '223.5.5.5'; status = 200; reason = 'ok'; path = '/api/demo/cn' },
    @{ ip = '45.33.32.156'; status = 403; reason = 'invalid_token'; path = '/api/demo/blocked' },
    @{ ip = '8.8.8.8'; status = 200; reason = 'ok'; path = '/api/demo/us' },
    @{ ip = '2001:4860:4860::8888'; status = 200; reason = 'ok'; path = '/api/demo/ipv6' },
    @{ ip = '127.0.0.1'; status = 200; reason = 'ok'; path = '/api/demo/private' }
)

$values = @()
foreach ($offset in 1..12) {
    $millis = $offset * 500
    foreach ($row in $rows) {
        $values += "(now64(3) + toIntervalMillisecond($millis), 'realtime-map-accept', 'accept-route', '$($row.ip)', $($row.status), '$($row.reason)', '$($row.path)', 1)"
    }
}

$insert = "INSERT INTO cardo.gateway_access_stream (occurred_at, gateway_id, route_id, client_ip, status, reject_reason, request_path, sample_rate) VALUES " + ($values -join ',')
Invoke-ClickHouse $insert | Out-Null

$sse = & curl.exe -sS -N --max-time 7 `
    -H "Cookie: cardo.panel=$panelCookie" `
    "$PanelBase/api/observability/realtime-map/stream" 2>$null
$sseText = ($sse | Out-String)

Assert-Cardo ($sseText -match 'event: traffic_frame') 'SSE 返回 traffic_frame'

$frames = @(Get-SseFrames $sseText)
Assert-Cardo ($frames.Count -gt 0) 'SSE 帧可解析为 JSON'

$arcs = @($frames | ForEach-Object { $_.arcs } | Where-Object { $null -ne $_ })
Assert-Cardo (($arcs | Where-Object { $_.isAttack -eq $false }).Count -gt 0) 'SSE 包含正常飞线'
Assert-Cardo (($arcs | Where-Object { $_.isAttack -eq $true }).Count -gt 0) 'SSE 包含攻击飞线'
Assert-Cardo (($arcs | Where-Object { $_.srcLabel -like '中国*' }).Count -gt 0) 'SSE 包含中文来源地名'
Assert-Cardo (($arcs | Where-Object { $_.rejectReason -eq 'invalid_token' }).Count -gt 0) 'SSE 包含拦截原因'
Assert-Cardo (($arcs | Where-Object { $_.srcIsCn -eq $true }).Count -gt 0) 'SSE 包含国内筛选标记'

Write-Host '清理合成流量...'
Clear-SyntheticRows

Write-Host ''
Write-Host '全部通过。浏览器打开 /realtime 查看青色正常飞线与红色拦截飞线。' -ForegroundColor Green
