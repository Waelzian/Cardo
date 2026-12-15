# 可选 Windows 专属样例：演示设备授权码流程，不参与 Linux/macOS 构建或验收。
# 需要 PowerShell 7+，用法：pwsh samples/windows/device-client.ps1 -BaseUrl http://localhost:5080
param(
    [string]$BaseUrl = 'http://localhost:5080',
    [string]$ClientId = 'demo-device',
    [string]$Scope = 'openid profile email offline_access',
    [string]$Resource = ''
)

$ErrorActionPreference = 'Stop'

function Invoke-TokenRequest {
    param([hashtable]$Body)

    try {
        return Invoke-RestMethod -Method Post -Uri "$BaseUrl/connect/token" -Body $Body -ContentType 'application/x-www-form-urlencoded'
    }
    catch {
        $response = $_.Exception.Response
        if ($null -eq $response) {
            throw
        }

        $stream = $response.GetResponseStream()
        $reader = New-Object System.IO.StreamReader($stream)
        $text = $reader.ReadToEnd()
        $reader.Dispose()
        $stream.Dispose()

        if ([string]::IsNullOrWhiteSpace($text)) {
            throw
        }

        return $text | ConvertFrom-Json
    }
}

$authorizationBody = @{
    client_id = $ClientId
    scope     = $Scope
}

if (-not [string]::IsNullOrWhiteSpace($Resource)) {
    $authorizationBody.resource = $Resource
}

$device = Invoke-RestMethod -Method Post -Uri "$BaseUrl/connect/device_authorization" `
    -Body $authorizationBody -ContentType 'application/x-www-form-urlencoded'

Write-Host ''
Write-Host '设备授权已创建。' -ForegroundColor Green
Write-Host "用户码：$($device.user_code)" -ForegroundColor Yellow
Write-Host "请在浏览器打开：$($device.verification_uri_complete)"
Write-Host "有效期：$($device.expires_in) 秒；轮询间隔：$($device.interval) 秒。"
Write-Host ''

$interval = [int]$device.interval

while ($true) {
    Start-Sleep -Seconds $interval

    $result = Invoke-TokenRequest @{
        grant_type  = 'urn:ietf:params:oauth:grant-type:device_code'
        client_id   = $ClientId
        device_code = $device.device_code
    }

    if ($result.access_token) {
        Write-Host '授权成功。' -ForegroundColor Green
        Write-Host "access_token：$($result.access_token)"
        Write-Host "scope：$($result.scope)"
        if ($result.refresh_token) {
            Write-Host 'refresh_token：已签发（离线访问）'
        }
        else {
            Write-Host 'refresh_token：未签发'
        }
        if ($result.id_token) {
            Write-Host 'id_token：已签发'
        }
        break
    }

    switch ($result.error) {
        'authorization_pending' {
            Write-Host '等待用户在浏览器中确认…'
            continue
        }
        'slow_down' {
            $interval += 5
            Write-Host "轮询过快，间隔调整为 $interval 秒。" -ForegroundColor Yellow
            continue
        }
        default {
            Write-Host "授权失败：$($result.error) - $($result.error_description)" -ForegroundColor Red
            exit 1
        }
    }
}
