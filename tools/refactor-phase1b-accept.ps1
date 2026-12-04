param(
    [string]$PanelBase = 'http://localhost:5080',
    [string]$IdpBase = 'http://localhost:5081',
    [string]$UserName = 'admin'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Net.Http
Add-Type -AssemblyName System.Web

$repoRoot = Split-Path -Parent $PSScriptRoot
$secretsPath = Join-Path $repoRoot 'deploy\secrets\dev.env'
if (-not (Test-Path $secretsPath)) {
    throw "缺少 $secretsPath；请先运行 tools/dev-start.ps1。"
}

$secrets = @{}
foreach ($line in Get-Content $secretsPath) {
    if ($line -match '^\s*([A-Za-z0-9_]+)\s*=\s*(.*)\s*$') {
        $secrets[$Matches[1]] = $Matches[2]
    }
}

$demoPassword = $secrets['CARDO_DEMO_PASSWORD']
$breakGlassPassword = $secrets['CARDO_BREAK_GLASS_PASSWORD']
$internalToken = $secrets['CARDO_IDP_INTERNAL_TOKEN']

$script:CookieJars = @{}

function New-CardoHttpClient([string]$BaseAddress) {
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    # 本机 HTTP + Secure Cookie：验收脚本自己维护 Cookie 罐；产品仍固定 Secure。
    $handler.UseCookies = $false
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.BaseAddress = [Uri]$BaseAddress
    $client.Timeout = [TimeSpan]::FromSeconds(30)
    $script:CookieJars[$client] = @{}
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

    $jar = $script:CookieJars[$Client]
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
        Status = [int]$response.StatusCode
        Location = $location
        Body = $body
    }
}

function Assert-Cardo([bool]$Condition, [string]$Message, $Response = $null) {
    if ($Condition) {
        Write-Host "  OK  $Message"
        return
    }

    if ($Response) {
        Write-Host "  FAIL $Message (status=$($Response.Status))"
        Write-Host $Response.Body
    }
    else {
        Write-Host "  FAIL $Message"
    }

    throw $Message
}

Write-Host '==> Static entries'
$panel = New-CardoHttpClient $PanelBase
$idp = New-CardoHttpClient $IdpBase

$panelLogin = Send-CardoRequest $panel 'GET' '/login'
Assert-Cardo ($panelLogin.Status -eq 200 -and $panelLogin.Body -match 'cardo-surface"\s+content="panel"') 'Panel /login serves panel HTML' $panelLogin

$portalLogin = Send-CardoRequest $idp 'GET' '/login'
Assert-Cardo ($portalLogin.Status -eq 200 -and $portalLogin.Body -match 'cardo-surface"\s+content="portal"') 'IdP /login serves portal HTML' $portalLogin

$panelHtml = Send-CardoRequest $panel 'GET' '/overview'
Assert-Cardo ($panelHtml.Status -eq 200 -and $panelHtml.Body -match 'cardo-surface"\s+content="panel"') 'Panel deep link falls back to panel HTML' $panelHtml

$portalHtml = Send-CardoRequest $idp 'GET' '/account/profile'
Assert-Cardo ($portalHtml.Status -eq 200 -and $portalHtml.Body -match 'cardo-surface"\s+content="portal"') 'Portal deep link falls back to portal HTML' $portalHtml

$wrongPortalPath = Send-CardoRequest $idp 'GET' '/overview'
Assert-Cardo ($wrongPortalPath.Status -eq 404) 'Portal rejects non-portal deep links' $wrongPortalPath

Write-Host '==> Origin boundaries'
$panelAuthMe = Send-CardoRequest $panel 'GET' '/api/auth/me'
Assert-Cardo ($panelAuthMe.Status -eq 404) 'Panel has no /api/auth/me' $panelAuthMe

$idpPanelSession = Send-CardoRequest $idp 'GET' '/api/panel/session'
Assert-Cardo ($idpPanelSession.Status -eq 404) 'IdP has no /api/panel/session' $idpPanelSession

Write-Host '==> Setup state'
$status = Send-CardoRequest $panel 'GET' '/api/setup/status'
Assert-Cardo ($status.Status -eq 200) 'GET /api/setup/status' $status
$statusJson = $status.Body | ConvertFrom-Json
Assert-Cardo ($null -ne $statusJson.controlInitialized) 'Setup status has controlInitialized' $status
Assert-Cardo ($null -ne $statusJson.idpInitialized) 'Setup status has idpInitialized' $status
Assert-Cardo ($null -ne $statusJson.idpReachable) 'Setup status has idpReachable' $status

if (-not $statusJson.controlInitialized) {
    $setupBody = @{
        platformName = 'Cardo'
        publicBaseUrl = $PanelBase
        userName = $UserName
        email = $null
        displayName = 'Cardo Admin'
        password = $demoPassword
        smtp = $null
    } | ConvertTo-Json -Depth 5

    $setup = Send-CardoRequest $panel 'POST' '/api/setup/complete' $setupBody @{
        'X-Requested-With' = 'cardo-console'
    }
    Assert-Cardo ($setup.Status -eq 200) 'Control Plane setup complete' $setup
}
elseif (-not $statusJson.idpInitialized) {
    $idpSetupBody = @{
        platformName = 'Cardo'
        userName = $UserName
        email = $null
        displayName = 'Cardo Admin'
        password = $demoPassword
        smtp = $null
    } | ConvertTo-Json -Depth 5

    $idpSetup = Send-CardoRequest $idp 'POST' '/api/internal/setup/complete' $idpSetupBody @{
        Authorization = "Bearer $internalToken"
    }
    Assert-Cardo ($idpSetup.Status -eq 200) 'IdP internal setup complete' $idpSetup
}

Write-Host '==> OIDC login via BFF'
$loginStart = Send-CardoRequest $panel 'GET' '/auth/login?returnUrl=/overview'
Assert-Cardo ($loginStart.Status -eq 302 -and $loginStart.Location -like "$IdpBase/connect/authorize*") 'Panel redirects to IdP authorize' $loginStart

$loginBody = @{ userName = $UserName; password = $demoPassword } | ConvertTo-Json
$login = Send-CardoRequest $idp 'POST' '/api/auth/login' $loginBody @{
    'X-Requested-With' = 'cardo-console'
}
Assert-Cardo ($login.Status -eq 200) 'IdP password login' $login

$authorize = Send-CardoRequest $idp 'GET' $loginStart.Location
if ($authorize.Status -eq 302 -and $authorize.Location -like "$IdpBase/consent*") {
    $consentUrl = [Uri]$authorize.Location
    $requestId = [System.Web.HttpUtility]::ParseQueryString($consentUrl.Query)['request_id']
    Assert-Cardo (-not [string]::IsNullOrWhiteSpace($requestId)) 'Consent request id'

    $decisionBody = @{ approve = $true; allowOfflineAccess = $true } | ConvertTo-Json
    $decision = Send-CardoRequest $idp 'POST' "/api/oidc/authorization-requests/$requestId/decision" $decisionBody @{
        'X-Requested-With' = 'cardo-console'
    }
    Assert-Cardo ($decision.Status -eq 200) 'Consent decision' $decision
    $continueUrl = ($decision.Body | ConvertFrom-Json).redirectUrl
    $continue = Send-CardoRequest $idp 'GET' $continueUrl
    Assert-Cardo ($continue.Status -eq 302 -and $continue.Location -like "$PanelBase/auth/callback*") 'Authorize continue' $continue
    $callbackUrl = $continue.Location
}
elseif ($authorize.Status -eq 302 -and $authorize.Location -like "$PanelBase/auth/callback*") {
    $callbackUrl = $authorize.Location
}
else {
    Assert-Cardo $false 'Authorize response' $authorize
    throw 'unreachable'
}

$callbackPath = ([Uri]$callbackUrl).PathAndQuery
$callback = Send-CardoRequest $panel 'GET' $callbackPath
Assert-Cardo ($callback.Status -eq 302) 'Panel OIDC callback' $callback

$session = Send-CardoRequest $panel 'GET' '/api/panel/session'
Assert-Cardo ($session.Status -eq 200) 'GET /api/panel/session' $session
$sessionJson = $session.Body | ConvertFrom-Json
Assert-Cardo ($sessionJson.userName -eq $UserName) 'Panel session user' $session
Assert-Cardo (($sessionJson.permissions -contains 'platform.admin')) 'Panel session permissions' $session

$switch = Send-CardoRequest $panel 'GET' '/auth/login?switch=1&returnUrl=/overview'
Assert-Cardo ($switch.Status -eq 302 -and $switch.Location -like "$IdpBase/connect/authorize*" -and $switch.Location -match 'prompt=select_account') 'Switch account forces IdP account selection' $switch
Assert-Cardo (-not [string]::IsNullOrWhiteSpace($sessionJson.idpIssuer)) 'Panel session issuer' $session

Write-Host '==> Panel BFF'
$users = Send-CardoRequest $panel 'GET' '/api/identity/users'
Assert-Cardo ($users.Status -eq 200) 'Identity admin BFF /api/identity/users' $users

$branding = Send-CardoRequest $panel 'GET' '/api/identity/settings/branding'
Assert-Cardo ($branding.Status -eq 200) 'Identity branding BFF' $branding

$info = Send-CardoRequest $panel 'GET' '/api/identity/settings/info'
Assert-Cardo ($info.Status -eq 200) 'Identity info BFF' $info

$controlSettings = Send-CardoRequest $panel 'GET' '/api/control/settings'
Assert-Cardo ($controlSettings.Status -eq 200) 'Control settings /api/control/settings' $controlSettings

$stepUpMethods = Send-CardoRequest $panel 'GET' '/api/account/step-up/methods'
Assert-Cardo ($stepUpMethods.Status -eq 200) 'Panel token step-up methods via BFF' $stepUpMethods

Write-Host '==> Break-glass'
$breakGlass = New-CardoHttpClient $PanelBase
$bgLogin = Send-CardoRequest $breakGlass 'POST' '/auth/break-glass' (@{
    password = $breakGlassPassword
} | ConvertTo-Json) @{ 'X-Requested-With' = 'cardo-console' }
Assert-Cardo ($bgLogin.Status -eq 200) 'Break-glass login' $bgLogin

$bgSession = Send-CardoRequest $breakGlass 'GET' '/api/panel/session'
Assert-Cardo ($bgSession.Status -eq 200) 'Break-glass session' $bgSession
$bgJson = $bgSession.Body | ConvertFrom-Json
Assert-Cardo ($bgJson.breakGlass -eq $true) 'Break-glass flag' $bgSession

$bgIdentity = Send-CardoRequest $breakGlass 'GET' '/api/identity/users'
Assert-Cardo ($bgIdentity.Status -eq 403) 'Break-glass cannot call identity APIs' $bgIdentity

Write-Host '==> Data boundary'
$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (Test-Path $podman) {
    $controlSchemas = (& $podman exec cardo-postgres psql -U cardo -d cardo -tAc "SELECT count(*) FROM information_schema.schemata WHERE schema_name IN ('identity','oidc')").Trim()
    Assert-Cardo ($controlSchemas -eq '0') 'Control DB has no identity/oidc schema'

    $idpControlTables = (& $podman exec cardo-postgres psql -U cardo -d cardo_idp -tAc "SELECT count(*) FROM information_schema.tables WHERE table_schema IN ('control','gateway','server','platform')").Trim()
    Assert-Cardo ($idpControlTables -eq '0') 'IdP DB has no control-plane tables'
}
else {
    Write-Host '  SKIP Podman not found; data boundary check skipped'
}

Write-Host ''
Write-Host 'Phase 1b acceptance passed.'
Write-Host 'Manual browser checklist:'
Write-Host '  - Panel /login: IdP button, expired/error state, break-glass disclosure'
Write-Host '  - Panel: logout, switch account, settings step-up, no-access page'
Write-Host '  - Portal: login, consent, device, account profile/security/sessions/authorizations'
Write-Host '  - IdP stopped: panel keeps cookie and shows unavailable; break-glass still works'
Write-Host '  - 1024/900/390 widths, keyboard-only login and settings'
