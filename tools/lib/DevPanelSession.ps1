##########################################################################
# 面板 OIDC 登录辅助：用于本机验收脚本以普通用户身份建立 cardo.panel 会话。
# 产品 Cookie 固定 Secure；本机 HTTP 场景由脚本自己维护 Cookie 罐。
##########################################################################

Add-Type -AssemblyName System.Net.Http
Add-Type -AssemblyName System.Web

$script:CardoCookieJars = @{}

function New-CardoHttpClient([string]$BaseAddress) {
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $false
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.BaseAddress = [Uri]$BaseAddress
    $client.Timeout = [TimeSpan]::FromSeconds(30)
    $script:CardoCookieJars[$client] = @{}
    return $client
}

function Send-CardoRequest {
    param(
        [System.Net.Http.HttpClient]$Client,
        [string]$Method,
        [string]$Path,
        [string]$Json = $null,
        [hashtable]$Headers = @{}
    )

    $request = New-Object System.Net.Http.HttpRequestMessage
    $request.Method = New-Object System.Net.Http.HttpMethod($Method)
    $request.RequestUri = [Uri]::new($Client.BaseAddress, $Path)

    $jar = $script:CardoCookieJars[$Client]
    if ($jar -and $jar.Count -gt 0) {
        $cookieHeader = (($jar.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join '; ')
        $request.Headers.TryAddWithoutValidation('Cookie', $cookieHeader) | Out-Null
    }

    if ($Json) {
        $request.Content = New-Object System.Net.Http.StringContent(
            $Json,
            [System.Text.Encoding]::UTF8,
            'application/json')
    }

    foreach ($key in $Headers.Keys) {
        $request.Headers.TryAddWithoutValidation($key, $Headers[$key]) | Out-Null
    }

    $response = $Client.SendAsync($request).GetAwaiter().GetResult()
    $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()

    $setCookies = @()
    try {
        $setCookies = $response.Headers.GetValues('Set-Cookie')
    }
    catch {
        $setCookies = @()
    }

    foreach ($setCookie in $setCookies) {
        $pair = ($setCookie -split ';')[0]
        $eq = $pair.IndexOf('=')
        if ($eq -le 0) {
            continue
        }

        $name = $pair.Substring(0, $eq).Trim()
        $value = $pair.Substring($eq + 1).Trim()

        if ($setCookie -match 'Max-Age=0' -or $setCookie -match 'expires=Thu, 01 Jan 1970') {
            $jar.Remove($name)
        }
        else {
            $jar[$name] = $value
        }
    }

    $location = $null
    if ($response.Headers.Location) {
        $location = $response.Headers.Location.ToString()
        if (-not $location.StartsWith('http', [StringComparison]::OrdinalIgnoreCase)) {
            $location = ([Uri]::new($Client.BaseAddress, $location)).ToString()
        }
    }

    return [pscustomobject]@{
        Status   = [int]$response.StatusCode
        Location = $location
        Body     = $body
    }
}

function Connect-CardoPanelSession {
    param(
        [System.Net.Http.HttpClient]$PanelClient,
        [System.Net.Http.HttpClient]$IdpClient,
        [string]$PanelBase,
        [string]$IdpBase,
        [string]$UserName,
        [string]$Password
    )

    $loginStart = Send-CardoRequest $PanelClient 'GET' '/auth/login?returnUrl=/overview'
    if ($loginStart.Status -ne 302 -or $loginStart.Location -notlike "$IdpBase/connect/authorize*") {
        throw "面板登录未跳转到 IdP authorize：$($loginStart.Status) $($loginStart.Location)"
    }

    $loginBody = @{ userName = $UserName; password = $Password } | ConvertTo-Json
    $login = Send-CardoRequest $IdpClient 'POST' '/api/auth/login' $loginBody @{
        'X-Requested-With' = 'cardo-console'
    }
    if ($login.Status -ne 200) {
        throw "IdP 登录失败：$($login.Status) $($login.Body)"
    }

    $authorize = Send-CardoRequest $IdpClient 'GET' $loginStart.Location
    if ($authorize.Status -eq 302 -and $authorize.Location -like "$IdpBase/consent*") {
        $consentUrl = [Uri]$authorize.Location
        $requestId = [System.Web.HttpUtility]::ParseQueryString($consentUrl.Query)['request_id']
        $decisionBody = @{ approve = $true; allowOfflineAccess = $true } | ConvertTo-Json
        $decision = Send-CardoRequest $IdpClient 'POST' "/api/oidc/authorization-requests/$requestId/decision" $decisionBody @{
            'X-Requested-With' = 'cardo-console'
        }
        if ($decision.Status -ne 200) {
            throw "同意授权失败：$($decision.Status) $($decision.Body)"
        }

        $continue = Send-CardoRequest $IdpClient 'GET' (($decision.Body | ConvertFrom-Json).redirectUrl)
        $authorize = $continue
    }

    if ($authorize.Status -ne 302 -or $authorize.Location -notlike "$PanelBase/auth/callback*") {
        throw "IdP 未回调面板：$($authorize.Status) $($authorize.Location)"
    }

    $callbackPath = ([Uri]$authorize.Location).PathAndQuery
    $callback = Send-CardoRequest $PanelClient 'GET' $callbackPath
    if ($callback.Status -ne 302) {
        throw "面板 OIDC 回调失败：$($callback.Status) $($callback.Body)"
    }

    $session = Send-CardoRequest $PanelClient 'GET' '/api/panel/session'
    if ($session.Status -ne 200) {
        throw "读取面板会话失败：$($session.Status) $($session.Body)"
    }

    return $session.Body | ConvertFrom-Json
}
