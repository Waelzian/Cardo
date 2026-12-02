param(
    [string]$BaseUrl = 'http://127.0.0.1:5080',
    [string]$UserName = 'admin',
    [string]$Password = 'CardoDemo!2026',
    [string]$TotpSecret,
    [string]$TotpCode
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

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
        $params.Body = ($Body | ConvertTo-Json -Depth 12)
    }

    return Invoke-RestMethod @params
}

function ConvertFrom-Base32([string]$value) {
    $alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
    $clean = $value.ToUpperInvariant().Replace(' ', '').TrimEnd('=')
    $bits = New-Object System.Text.StringBuilder

    foreach ($ch in $clean.ToCharArray()) {
        $index = $alphabet.IndexOf($ch)
        if ($index -lt 0) { throw "TOTP secret 含非法字符：$ch" }
        [void]$bits.Append([Convert]::ToString($index, 2).PadLeft(5, '0'))
    }

    $binary = $bits.ToString()
    $bytes = New-Object System.Collections.Generic.List[byte]

    for ($i = 0; $i + 8 -le $binary.Length; $i += 8) {
        $bytes.Add([Convert]::ToByte($binary.Substring($i, 8), 2))
    }

    return $bytes.ToArray()
}

function Get-TotpCode([string]$secret) {
    $key = ConvertFrom-Base32 $secret
    $counter = [int64][Math]::Floor(([DateTimeOffset]::UtcNow.ToUnixTimeSeconds()) / 30)
    $counterBytes = [BitConverter]::GetBytes($counter)
    [Array]::Reverse($counterBytes)

    $hmac = New-Object System.Security.Cryptography.HMACSHA1
    $hmac.Key = $key
    $hash = $hmac.ComputeHash($counterBytes)
    $offset = $hash[$hash.Length - 1] -band 0x0f
    # PowerShell 的 -shl/-bor 同优先级且左结合，必须写成乘法或逐项加括号。
    $binary = ($hash[$offset] -band 0x7f) * 16777216 +
              $hash[$offset + 1] * 65536 +
              $hash[$offset + 2] * 256 +
              $hash[$offset + 3]

    return ($binary % 1000000).ToString('000000')
}

# ---------------------------------------------------------------- login and step-up
. (Join-Path $PSScriptRoot 'lib\DevSession.ps1')
Connect-CardoSession -Session $session -BaseUrl $BaseUrl -UserName $UserName -Password $Password | Out-Null

$code = $TotpCode
if (-not $code -and $TotpSecret) {
    $code = Get-TotpCode $TotpSecret
}

if (-not $code) {
    throw 'bearer 压测需要 MFA 再认证：请先在门户“安全”页绑定验证器，再用 -TotpSecret 或 -TotpCode 运行本脚本。'
}

Invoke-Cardo POST '/api/account/step-up' @{ method = 'otp'; code = $code } | Out-Null
Write-Host '已通过 TOTP 再认证。'

# ---------------------------------------------------------------- resource and scope
$resourceIdentifier = 'urn:cardo:resource:orders'
$scopeName = 'orders.read'

$resources = Invoke-Cardo GET '/api/identity/resources'
$resource = $resources | Where-Object { $_.identifier -eq $resourceIdentifier } | Select-Object -First 1

if (-not $resource) {
    $resource = Invoke-Cardo POST '/api/identity/resources' @{
        identifier                = $resourceIdentifier
        displayName               = 'Orders API'
        description               = 'Bearer load test resource'
        enabled                   = $true
        accessTokenLifetimeSeconds = 3600
        includeEmailClaim         = $false
        includeGroupsClaim        = $false
    }
    Write-Host "创建资源 $resourceIdentifier"
}

$detail = Invoke-Cardo GET "/api/identity/resources/$($resource.id)"
$scope = $detail.scopes | Where-Object { $_.name -eq $scopeName } | Select-Object -First 1

if (-not $scope) {
    $scope = Invoke-Cardo POST "/api/identity/resources/$($resource.id)/scopes" @{
        name        = $scopeName
        displayName = 'Read orders'
        description = 'M2 load test scope'
    }
    Write-Host "创建 Scope $scopeName"
}

# ---------------------------------------------------------------- service client
$clientId = "m2-load-$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds())"
$client = Invoke-Cardo POST '/api/identity/clients' @{
    clientId                = $clientId
    displayName             = 'M2 Load Test'
    description             = 'Local k6 bearer client'
    type                    = 'service'
    enabled                 = $true
    consentMode             = 'preauthorized'
    allowOfflineAccess      = $false
    redirectUris            = @()
    postLogoutRedirectUris  = @()
    allowedResourceIds      = @($resource.id)
    allowedScopeIds         = @($scope.id)
    accessTokenLifetimeSeconds = 3600
    idTokenLifetimeSeconds  = $null
    refreshTokenLifetimeDays = $null
}

Write-Host "创建服务客户端 $clientId"

$tokenResponse = Invoke-RestMethod -Method Post -Uri "$BaseUrl/connect/token" -WebSession $session -ContentType 'application/x-www-form-urlencoded' -Body @{
    grant_type    = 'client_credentials'
    client_id     = $clientId
    client_secret = $client.ClientSecret
    resource      = $resourceIdentifier
    scope         = $scopeName
}

if (-not $tokenResponse.access_token) {
    throw '未取得 access_token。'
}

Write-Host ''
Write-Host 'Bearer 压测令牌已就绪（1 小时有效）：'
Write-Host "`$env:CARDO_M2_TOKEN = '$($tokenResponse.access_token)'"
Write-Host "pwsh tools/m2-load.ps1 -Segment bearer -Token `$env:CARDO_M2_TOKEN"
