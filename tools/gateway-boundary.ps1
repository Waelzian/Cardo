param(
    [string]$DevBase = 'http://127.0.0.1:9080',
    [string]$StgBase = 'http://127.0.0.1:9081'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$script:passed = 0
$script:failed = 0

function Invoke-Probe {
    param(
        [string]$Method = 'GET',
        [string]$Url,
        [hashtable]$Headers = @{},
        [string]$Body = $null
    )

    $headerFile = [System.IO.Path]::GetTempFileName()
    $bodyFile = [System.IO.Path]::GetTempFileName()
    $requestFile = $null

    $arguments = @('-s', '-D', $headerFile, '-o', $bodyFile, '-w', '%{http_code}', '-X', $Method, $Url)
    foreach ($key in $Headers.Keys) {
        $arguments += @('-H', "$key`: $($Headers[$key])")
    }

    if (-not [string]::IsNullOrEmpty($Body)) {
        $requestFile = [System.IO.Path]::GetTempFileName()
        [System.IO.File]::WriteAllText($requestFile, $Body, (New-Object System.Text.UTF8Encoding($false)))
        $arguments += @('-H', 'Content-Type: application/json', '--data-binary', "@$requestFile")
    }

    $status = & curl.exe @arguments
    $headerText = if (Test-Path $headerFile) { Get-Content $headerFile -Raw } else { '' }
    $bodyText = if (Test-Path $bodyFile) { Get-Content $bodyFile -Raw } else { '' }
    Remove-Item $headerFile, $bodyFile -Force -ErrorAction SilentlyContinue
    if ($requestFile) {
        Remove-Item $requestFile -Force -ErrorAction SilentlyContinue
    }

    [pscustomobject]@{
        Status  = [int]$status
        Headers = $headerText
        Body    = $bodyText
    }
}

function Check {
    param(
        [string]$Name,
        [string]$Expected,
        [string]$Actual,
        [bool]$Passed
    )

    if ($Passed) {
        $script:passed++
        Write-Host ("[通过] {0} | 预期：{1} | 实际：{2}" -f $Name, $Expected, $Actual)
    }
    else {
        $script:failed++
        Write-Host ("[失败] {0} | 预期：{1} | 实际：{2}" -f $Name, $Expected, $Actual) -ForegroundColor Red
    }
}

function Has-Header {
    param([string]$Headers, [string]$Name, $Value = $null)

    $pattern = "(?im)^\s*" + [regex]::Escape($Name) + "\s*:\s*(.*?)\s*$"
    $match = [regex]::Match($Headers, $pattern)
    if (-not $match.Success) {
        return $false
    }

    if ($null -eq $Value) {
        return $true
    }

    return $match.Groups[1].Value -eq $Value
}

function Header-Value {
    param([string]$Headers, [string]$Name)

    $pattern = "(?im)^\s*" + [regex]::Escape($Name) + "\s*:\s*(.*?)\s*$"
    $match = [regex]::Match($Headers, $pattern)
    if ($match.Success) {
        return $match.Groups[1].Value
    }

    return $null
}

Write-Host '=== 网关边界案例（开发环境 9080 / 预发环境 9081） ==='
Write-Host ''

$public = Invoke-Probe -Url "$DevBase/api/orders/ping"
Check '公开访问 + 全局限流响应头' 'HTTP 200，且带 X-RateLimit-Limit 与 X-Request-Id' `
    ("HTTP {0}" -f $public.Status) `
    ($public.Status -eq 200 -and (Has-Header $public.Headers 'X-RateLimit-Limit') -and (Has-Header $public.Headers 'X-Request-Id'))

$strip = Invoke-Probe -Url "$DevBase/api/orders/ping" -Headers @{ Authorization = 'Bearer evil'; 'X-Cardo-Route-Id' = 'fake' }
$stripBody = $strip.Body | ConvertFrom-Json
Check '公开访问剥离 Authorization' '上游收到空 authorization' `
    ("authorization='{0}'" -f $stripBody.authorization) `
    ($strip.Status -eq 200 -and [string]::IsNullOrEmpty($stripBody.authorization))

$missing = Invoke-Probe -Method POST -Url "$DevBase/api/orders/ping" -Body '{"name":"ok"}'
Check 'API Key 缺失' 'HTTP 401 + WWW-Authenticate' `
    ("HTTP {0}" -f $missing.Status) `
    ($missing.Status -eq 401 -and (Has-Header $missing.Headers 'WWW-Authenticate'))

$wrong = Invoke-Probe -Method POST -Url "$DevBase/api/orders/ping" -Headers @{ apikey = 'wrong-key' } -Body '{"name":"ok"}'
Check 'API Key 错误' 'HTTP 401' ("HTTP {0}" -f $wrong.Status) ($wrong.Status -eq 401)

$valid = Invoke-Probe -Method POST -Url "$DevBase/api/orders/ping" -Headers @{ apikey = 'cardo_dev_orders_2026_9f3a7c1e' } -Body '{"name":"ok"}'
Check 'API Key 有效 + 按调用方限流' 'HTTP 200 + 上游收到 partner_orders + X-RateLimit-Limit=30' `
    ("HTTP {0}, consumerInBody={1}, limit={2}" -f $valid.Status, ($valid.Body -match 'X-Consumer-Username":"partner_orders'), (Header-Value $valid.Headers 'X-RateLimit-Limit')) `
    ($valid.Status -eq 200 -and ($valid.Body -match 'X-Consumer-Username":"partner_orders') -and (Has-Header $valid.Headers 'X-RateLimit-Limit' '30'))

$expired = Invoke-Probe -Method POST -Url "$DevBase/api/orders/ping" -Headers @{ apikey = 'cardo_dev_reports_expired_2026' } -Body '{"name":"ok"}'
Check 'API Key 过期' 'HTTP 401' ("HTTP {0}" -f $expired.Status) ($expired.Status -eq 401)

$revoked = Invoke-Probe -Method POST -Url "$DevBase/api/orders/ping" -Headers @{ apikey = 'cardo_dev_batch_revoked_2026' } -Body '{"name":"ok"}'
Check 'API Key 已撤销' 'HTTP 401' ("HTTP {0}" -f $revoked.Status) ($revoked.Status -eq 401)

$bearer = Invoke-Probe -Url "$DevBase/api/internal/orders/ping"
Check '身份令牌缺失' 'HTTP 401 + Bearer 质询' `
    ("HTTP {0}" -f $bearer.Status) `
    ($bearer.Status -eq 401 -and (Has-Header $bearer.Headers 'WWW-Authenticate'))

$param = Invoke-Probe -Url "$DevBase/v2/orders/123"
Check '参数化路径匹配' 'HTTP 200' ("HTTP {0}" -f $param.Status) ($param.Status -eq 200)

$paramExtra = Invoke-Probe -Url "$DevBase/v2/orders/123/items"
Check '参数化路径多一段不匹配' 'HTTP 404' ("HTTP {0}" -f $paramExtra.Status) ($paramExtra.Status -eq 404)

$put = Invoke-Probe -Method PUT -Url "$DevBase/api/orders/ping"
Check '方法不在清单' 'HTTP 404' ("HTTP {0}" -f $put.Status) ($put.Status -eq 404)

$grayOff = Invoke-Probe -Url "$DevBase/api/gray/ping"
$grayOffBody = $grayOff.Body | ConvertFrom-Json
Check '分流未命中走主上游' 'upstream-a' $grayOffBody.instance ($grayOffBody.instance -eq 'upstream-a')

$grayHits = New-Object System.Collections.Generic.List[string]
for ($i = 0; $i -lt 8; $i++) {
    $r = Invoke-Probe -Url "$DevBase/api/gray/ping" -Headers @{ 'X-Gray' = 'on' }
    $grayHits.Add(($r.Body | ConvertFrom-Json).instance)
}
Check '分流命中按 50/50 分布' '同时出现 upstream-a 与 upstream-b' ($grayHits -join ',') `
    (($grayHits -contains 'upstream-a') -and ($grayHits -contains 'upstream-b'))

$cors = Invoke-Probe -Method OPTIONS -Url "$DevBase/api/cors/ping" -Headers @{ Origin = 'https://demo.cardo.local'; 'Access-Control-Request-Method' = 'GET' }
Check 'CORS 预检' 'HTTP 200 + Access-Control-Allow-Origin' `
    ("HTTP {0}, ACAO={1}" -f $cors.Status, (Header-Value $cors.Headers 'Access-Control-Allow-Origin')) `
    ($cors.Status -eq 200 -and (Has-Header $cors.Headers 'Access-Control-Allow-Origin' 'https://demo.cardo.local'))

$corsNoVar = Invoke-Probe -Method OPTIONS -Url "$DevBase/api/cors-conditional/ping" -Headers @{ Origin = 'https://demo.cardo.local'; 'Access-Control-Request-Method' = 'GET' }
Check 'CORS + 路由条件：预检缺条件' 'HTTP 404' ("HTTP {0}" -f $corsNoVar.Status) ($corsNoVar.Status -eq 404)

$corsWithVar = Invoke-Probe -Method OPTIONS -Url "$DevBase/api/cors-conditional/ping" -Headers @{ Origin = 'https://demo.cardo.local'; 'Access-Control-Request-Method' = 'GET'; 'X-Demo' = 'on' }
Check 'CORS + 路由条件：预检满足条件' 'HTTP 200 + ACAO' `
    ("HTTP {0}, ACAO={1}" -f $corsWithVar.Status, (Header-Value $corsWithVar.Headers 'Access-Control-Allow-Origin')) `
    ($corsWithVar.Status -eq 200 -and (Has-Header $corsWithVar.Headers 'Access-Control-Allow-Origin' 'https://demo.cardo.local'))

$rateStatuses = New-Object System.Collections.Generic.List[int]
$rateJobs = @()
for ($i = 0; $i -lt 10; $i++) {
    $outFile = [System.IO.Path]::GetTempFileName()
    $process = Start-Process -FilePath 'curl.exe' `
        -ArgumentList @('-s', '-o', 'NUL', '-w', '%{http_code}', "$DevBase/api/rate-limit/ping") `
        -RedirectStandardOutput $outFile -NoNewWindow -PassThru
    $rateJobs += @{ Process = $process; File = $outFile }
}
foreach ($job in $rateJobs) {
    $job.Process.WaitForExit()
    $code = Get-Content $job.File -Raw
    Remove-Item $job.File -Force -ErrorAction SilentlyContinue
    if ($code) {
        $rateStatuses.Add([int]$code.Trim())
    }
}
Check '漏桶限流并发拒绝' '至少一个 429' ($rateStatuses -join ',') ($rateStatuses -contains 429)

$breakerOpened = $false
for ($i = 0; $i -lt 5; $i++) {
    $r = Invoke-Probe -Url "$DevBase/api/breaker/ping"
    if (Has-Header $r.Headers 'X-Breaker' 'open') {
        $breakerOpened = $true
        break
    }
}
Check '熔断打开' '出现 X-Breaker: open' ($breakerOpened.ToString()) $breakerOpened

$cache1 = Invoke-Probe -Url "$DevBase/api/cache/ping"
$cache2 = Invoke-Probe -Url "$DevBase/api/cache/ping"
Check '响应缓存' '第二次 Apisix-Cache-Status=HIT' `
    ("{0} -> {1}" -f (Header-Value $cache1.Headers 'Apisix-Cache-Status'), (Header-Value $cache2.Headers 'Apisix-Cache-Status')) `
    ((Header-Value $cache2.Headers 'Apisix-Cache-Status') -eq 'HIT')

$rewrite = Invoke-Probe -Url "$DevBase/api/rewrite/ping"
Check '响应头改写' 'X-Demo-Rewrite: on' (Header-Value $rewrite.Headers 'X-Demo-Rewrite') `
    ((Header-Value $rewrite.Headers 'X-Demo-Rewrite') -eq 'on')

$invalid = Invoke-Probe -Method POST -Url "$DevBase/api/validate/x" -Body '{"name":"a"}'
$validBody = Invoke-Probe -Method POST -Url "$DevBase/api/validate/x" -Body '{"name":"ok"}'
Check '请求体校验' '短 name -> 400；合法 name -> 200' `
    ("{0} -> {1}" -f $invalid.Status, $validBody.Status) `
    ($invalid.Status -eq 400 -and $validBody.Status -eq 200)

$deny = Invoke-Probe -Url "$DevBase/api/ip-deny/ping"
Check 'IP 黑名单' 'HTTP 403' ("HTTP {0}" -f $deny.Status) ($deny.Status -eq 403)

$stgValid = Invoke-Probe -Method POST -Url "$StgBase/api/orders/ping" -Headers @{ apikey = 'cardo_stg_orders_2026_9f3a7c1e' } -Body '{"name":"ok"}'
Check '预发环境独立密钥' 'HTTP 200 + 上游收到 partner_orders' `
    ("HTTP {0}, consumerInBody={1}" -f $stgValid.Status, ($stgValid.Body -match 'X-Consumer-Username":"partner_orders')) `
    ($stgValid.Status -eq 200 -and ($stgValid.Body -match 'X-Consumer-Username":"partner_orders'))

$tcp = $null
try {
    $client = [System.Net.Sockets.TcpClient]::new('127.0.0.1', 9100)
    $stream = $client.GetStream()
    $writer = [System.IO.StreamWriter]::new($stream)
    $writer.AutoFlush = $true
    $writer.WriteLine('hello-l4')
    $reader = [System.IO.StreamReader]::new($stream)
    $tcp = $reader.ReadLine()
    $client.Dispose()
}
catch {
    $tcp = $_.Exception.Message
}
Check '四层 TCP 回显' 'hello-l4' $tcp ($tcp -eq 'hello-l4')

Write-Host ''
Write-Host ("结果：通过 {0}，失败 {1}" -f $script:passed, $script:failed)
if ($script:failed -gt 0) {
    exit 1
}
