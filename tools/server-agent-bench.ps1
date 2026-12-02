param(
    [int]$Agents = 20,
    [int]$Minutes = 10,
    [string]$BaseUrl = 'http://127.0.0.1:5080',
    [string]$UserName = 'admin',
    [string]$Password = 'CardoDemo!2026',
    [string]$TotpCode = '',
    [string]$PanelUrl = '',
    [string]$Image = 'docker.io/library/alpine:3.20',
    [int]$TransferMb = 0,
    [string]$FilesRoot = '/var/lib/cardo-agent/files',
    [switch]$Keep
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$agentDir = Join-Path $repoRoot 'agent'
$binary = Join-Path $agentDir 'bin\linux-amd64\cardo-agent'
$workDir = Join-Path $env:TEMP 'cardo-bench'
$prefix = "bench-$([DateTime]::UtcNow.ToString('MMddHHmm'))"
$containerPrefix = "cardo-$prefix"

$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    $command = Get-Command podman -ErrorAction SilentlyContinue
    if (-not $command) { throw '未找到 podman。' }
    $podman = $command.Source
}

if (-not $PanelUrl) {
    $wsl = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
        Where-Object { $_.InterfaceAlias -like 'vEthernet (WSL*' } |
        Select-Object -First 1
    $PanelUrl = if ($wsl) { "https://$($wsl.IPAddress):5443" } else { 'https://host.containers.internal:5443' }
}

function Invoke-Cardo {
    param([string]$Method, [string]$Path, $Body, $Session)

    $params = @{
        Uri         = "$BaseUrl$Path"
        Method      = $Method
        WebSession  = $Session
        Headers     = @{ 'X-Requested-With' = 'cardo-console' }
        ContentType = 'application/json'
    }

    if ($null -ne $Body) {
        $params.Body = ($Body | ConvertTo-Json -Depth 8)
    }

    return Invoke-RestMethod @params
}

function Get-Percentile {
    param([double[]]$Values, [double]$Percentile)
    if ($Values.Count -eq 0) { return 0 }
    $sorted = $Values | Sort-Object
    $index = [Math]::Min($sorted.Count - 1, [Math]::Ceiling($sorted.Count * $Percentile) - 1)
    return $sorted[$index]
}

function New-BenchFile {
    param([string]$Path, [int]$Megabytes)

    $buffer = [byte[]]::new(1MB)
    [Random]::new(42).NextBytes($buffer)
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Create, [IO.FileAccess]::Write)

    try {
        for ($i = 0; $i -lt $Megabytes; $i++) {
            $stream.Write($buffer, 0, $buffer.Length)
        }
    }
    finally {
        $stream.Dispose()
    }
}

function Invoke-BenchBulkTransfer {
    param(
        $Session,
        [string]$ServerId,
        [string]$BaseUrl,
        [string]$LocalFile,
        [string]$RemotePath
    )

    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.CookieContainer = $Session.Cookies
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromMinutes(30)
    $escaped = [uri]::EscapeDataString($RemotePath)
    $latencies = [System.Collections.Generic.List[double]]::new()
    $content = $null

    try {
        $content = [System.Net.Http.StreamContent]::new([IO.File]::OpenRead($LocalFile))
        $content.Headers.ContentType =
            [System.Net.Http.Headers.MediaTypeHeaderValue]::new('application/octet-stream')

        $request = [System.Net.Http.HttpRequestMessage]::new(
            [System.Net.Http.HttpMethod]::Post,
            "$BaseUrl/api/servers/$ServerId/files/upload?path=$escaped")
        $request.Headers.Add('X-Requested-With', 'cardo-console')
        $request.Headers.Add('X-Transfer-Id', [guid]::NewGuid().ToString())
        $request.Content = $content

        $watch = [Diagnostics.Stopwatch]::StartNew()
        $task = $client.SendAsync($request, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead)

        while (-not $task.IsCompleted) {
            $elapsed = Measure-Command {
                Invoke-Cardo GET "/api/servers/$ServerId/telemetry?window=10m" $null $Session | Out-Null
            }
            $latencies.Add($elapsed.TotalMilliseconds)
            Start-Sleep -Milliseconds 200
        }

        $response = $task.GetAwaiter().GetResult()
        $watch.Stop()

        if (-not $response.IsSuccessStatusCode) {
            $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            throw "bulk 上传失败：$($response.StatusCode) $body"
        }

        $uploadMbps = (Get-Item $LocalFile).Length / 1MB / $watch.Elapsed.TotalSeconds
        $response.Dispose()
        $request.Dispose()

        $request = [System.Net.Http.HttpRequestMessage]::new(
            [System.Net.Http.HttpMethod]::Get,
            "$BaseUrl/api/servers/$ServerId/files/download?path=$escaped")
        $request.Headers.Add('X-Requested-With', 'cardo-console')

        $watch = [Diagnostics.Stopwatch]::StartNew()
        $task = $client.SendAsync($request)

        while (-not $task.IsCompleted) {
            $elapsed = Measure-Command {
                Invoke-Cardo GET "/api/servers/$ServerId/telemetry?window=10m" $null $Session | Out-Null
            }
            $latencies.Add($elapsed.TotalMilliseconds)
            Start-Sleep -Milliseconds 200
        }

        $response = $task.GetAwaiter().GetResult()
        $watch.Stop()

        if (-not $response.IsSuccessStatusCode) {
            $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            throw "bulk 下载失败：$($response.StatusCode) $body"
        }

        $bytes = $response.Content.Headers.ContentLength
        if ($null -eq $bytes) { $bytes = (Get-Item $LocalFile).Length }
        $downloadMbps = $bytes / 1MB / $watch.Elapsed.TotalSeconds

        $response.Dispose()
        $request.Dispose()

        return [pscustomobject]@{
            UploadMbps   = $uploadMbps
            DownloadMbps = $downloadMbps
            Latencies    = $latencies.ToArray()
        }
    }
    finally {
        if ($null -ne $content) { $content.Dispose() }
        $client.Dispose()
        $handler.Dispose()
    }
}

function Wait-Online {
    param($Session, [string[]]$Names, [int]$Seconds)

    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $list = Invoke-Cardo GET "/api/servers?limit=100&q=$prefix" $null $Session
        $online = @($list.items | Where-Object { $Names -contains $_.name -and $_.agent -and $_.agent.status -eq 'online' })
        Write-Host "  在线 $($online.Count)/$($Names.Count)"
        if ($online.Count -eq $Names.Count) { return $online }
        Start-Sleep -Seconds 3
    }

    throw "等待 Agent 上线超时（$Seconds 秒）。"
}

$servers = @()
$containers = @()
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

try {
    Write-Host '=== 1/5 登录并完成 MFA step-up ==='
    . (Join-Path $PSScriptRoot 'lib\DevSession.ps1')
    Connect-CardoSession -Session $session -BaseUrl $BaseUrl -UserName $UserName -Password $Password | Out-Null

    if ($TotpCode) {
        $elevated = Invoke-Cardo POST '/api/account/step-up' @{ method = 'otp'; code = $TotpCode } $session
        Write-Host "  step-up 成功（$($elevated.method)，$($elevated.windowSeconds) 秒）"
    } else {
        Write-Host '  未提供 -TotpCode；若管理端要求 MFA，签发 token 会失败。'
    }

    Write-Host "=== 2/5 创建 $Agents 台基准服务器 ==="
    $tokens = @()
    for ($i = 1; $i -le $Agents; $i++) {
        $name = "$prefix-$i"
        $server = Invoke-Cardo POST '/api/servers' @{
            name            = $name
            hostname        = $name
            displayAddress  = '127.0.0.1'
            environmentId   = $null
            tags            = @('bench')
            readOnly        = $false
            filesEnabled    = ($TransferMb -gt 0 -and $i -eq 1)
            terminalEnabled = $false
            approvalActions = @()
        } $session

        $servers += $server

        $issued = Invoke-Cardo POST "/api/servers/$($server.id)/enrollment-tokens" $null $session
        $tokens += @{ id = $server.id; name = $name; token = $issued.token; sha = $issued.serverCertificateSha256 }    }

    Write-Host '=== 3/5 构建基准镜像 ==='
    New-Item -ItemType Directory -Force -Path $workDir | Out-Null

    $env:GOOS = 'linux'
    $env:GOARCH = 'amd64'
    $env:CGO_ENABLED = '0'
    if (-not $env:GOTOOLCHAIN) { $env:GOTOOLCHAIN = 'go1.25.5' }
    Push-Location $agentDir
    try {
        & go build -o $binary ./cmd/cardo-agent
        if ($LASTEXITCODE -ne 0) { throw 'Linux Agent 构建失败。' }
    }
    finally {
        Pop-Location
        Remove-Item Env:GOOS, Env:GOARCH, Env:CGO_ENABLED -ErrorAction SilentlyContinue
    }

    Copy-Item $binary (Join-Path $workDir 'cardo-agent') -Force
    @'
FROM docker.io/library/alpine:3.20
COPY cardo-agent /usr/local/bin/cardo-agent
RUN chmod +x /usr/local/bin/cardo-agent
ENTRYPOINT ["/bin/sh", "-c", "set -e; mkdir -p /var/lib/cardo-agent /var/lib/cardo-agent/files; if [ ! -f /var/lib/cardo-agent/agent.json ]; then /usr/local/bin/cardo-agent enroll --role server --panel \"$CARDO_PANEL\" --token \"$CARDO_TOKEN\" --name \"$CARDO_NAME\" --server-cert-sha256 \"$CARDO_SHA\" --data-dir /var/lib/cardo-agent; fi; exec /usr/local/bin/cardo-agent run --data-dir /var/lib/cardo-agent"]
'@ | Set-Content (Join-Path $workDir 'Containerfile') -Encoding ASCII

    $buildTag = "cardo-agent-bench:$prefix"
    & $podman build -t $buildTag $workDir | Out-Null
    if ($LASTEXITCODE -ne 0) { throw '基准镜像构建失败。' }

    Write-Host '=== 4/5 启动 Agent 并预热 ==='
    foreach ($item in $tokens) {
        $container = "$containerPrefix-$($item.name.Split('-')[-1])"
        & $podman rm -f $container 2>$null | Out-Null
        & $podman volume rm -f $container 2>$null | Out-Null
        & $podman volume create $container | Out-Null

        & $podman run -d --name $container `
            --add-host host.containers.internal:host-gateway `
            -v "${container}:/var/lib/cardo-agent" `
            -e "CARDO_PANEL=$PanelUrl" `
            -e "CARDO_TOKEN=$($item.token)" `
            -e "CARDO_SHA=$($item.sha)" `
            -e "CARDO_NAME=$($item.name)" `
            -e "CARDO_FILES_ROOTS=$FilesRoot" `
            $buildTag | Out-Null

        $containers += $container
    }

    $online = Wait-Online $session $tokens.name 180
    Write-Host "  $($online.Count) 台 Agent 已在线，预热 15 秒。"
    Start-Sleep -Seconds 15

    if ($TransferMb -gt 0) {
        Write-Host "=== 4.5/5 bulk 吞吐与传输期控制面延迟（$TransferMb MB）==="
        $benchFile = Join-Path $workDir "bulk-$prefix.bin"
        New-BenchFile -Path $benchFile -Megabytes $TransferMb

        try {
            $metrics = Invoke-BenchBulkTransfer `
                -Session $session `
                -ServerId $tokens[0].id `
                -BaseUrl $BaseUrl `
                -LocalFile $benchFile `
                -RemotePath "$FilesRoot/bulk-$prefix.bin"

            Write-Host "  bulk 上传 / 下载 : $([Math]::Round($metrics.UploadMbps, 1)) MB/s / $([Math]::Round($metrics.DownloadMbps, 1)) MB/s"
            Write-Host "  传输期控制面 p50 / p99 : $([Math]::Round((Get-Percentile $metrics.Latencies 0.5), 1)) ms / $([Math]::Round((Get-Percentile $metrics.Latencies 0.99), 1)) ms（$($metrics.Latencies.Count) 次）"
        }
        finally {
            Remove-Item $benchFile -Force -ErrorAction SilentlyContinue
        }
    }

    Write-Host "=== 5/5 采样 $Minutes 分钟 ==="
    $latencies = New-Object System.Collections.Generic.List[double]
    $deadline = (Get-Date).AddMinutes($Minutes)

    while ((Get-Date) -lt $deadline) {
        foreach ($server in $tokens) {
            $elapsed = Measure-Command {
                Invoke-Cardo GET "/api/servers/$($server.id)/telemetry?window=10m" $null $session | Out-Null
            }
            $latencies.Add($elapsed.TotalMilliseconds)
        }

        $stats = & $podman stats --no-stream --format '{{.Name}}|{{.CPUPerc}}|{{.MemUsage}}' |
            Where-Object { $_ -match [regex]::Escape($containerPrefix) }
        Write-Host "  采样 $($latencies.Count) 次；容器 $($stats.Count) 个"
        Start-Sleep -Seconds 10
    }

    $values = $latencies.ToArray()
    $cpuValues = @()
    $memValues = @()

    foreach ($line in (& $podman stats --no-stream --format '{{.Name}}|{{.CPUPerc}}|{{.MemUsage}}')) {
        $parts = $line.Split('|')
        if ($parts.Count -lt 3 -or $parts[0] -notlike "$containerPrefix*") { continue }
        $cpuValues += [double]($parts[1].TrimEnd('%'))
        $memValues += $parts[2]
    }

    Write-Host ''
    Write-Host '===== 基准结果 ====='
    Write-Host "Agent 数            : $($online.Count)"
    Write-Host "遥测 API 请求数     : $($values.Count)"
    Write-Host "遥测 API p50 / p99  : $([Math]::Round((Get-Percentile $values 0.5), 1)) ms / $([Math]::Round((Get-Percentile $values 0.99), 1)) ms"
    Write-Host "Agent CPU 平均/最大 : $([Math]::Round(($cpuValues | Measure-Object -Average).Average, 2))% / $([Math]::Round(($cpuValues | Measure-Object -Maximum).Maximum, 2))%"
    Write-Host "Agent 内存          : $($memValues | Select-Object -First 3) ..."

    if (-not $Keep) {
        Write-Host '清理基准资源...'
        foreach ($container in $containers) {
            & $podman rm -f $container 2>$null | Out-Null
            & $podman volume rm -f $container 2>$null | Out-Null
        }

        foreach ($server in $servers) {
            Invoke-Cardo DELETE "/api/servers/$($server.id)" $null $session | Out-Null
        }
    } else {
        Write-Host "保留资源：$containerPrefix-*（-Keep）"
    }
}
catch {
    Write-Host "基准失败：$($_.Exception.Message)" -ForegroundColor Red
    if (-not $Keep) {
        foreach ($container in $containers) {
            & $podman rm -f $container 2>$null | Out-Null
            & $podman volume rm -f $container 2>$null | Out-Null
        }

        foreach ($server in $servers) {
            try { Invoke-Cardo DELETE "/api/servers/$($server.id)" $null $session | Out-Null } catch { }
        }
    }
    throw
}

