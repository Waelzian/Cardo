##########################################################################
# 本机脚本的会话登录辅助。
# 会话 Cookie 固定 Secure；浏览器把 http://localhost 视为安全上下文，但
# .NET 的 CookieContainer 不会在 HTTP 上发送 Secure Cookie。这里解析
# Set-Cookie 并加入 Secure=false 的等价 Cookie，让脚本行为与浏览器一致。
##########################################################################

function Connect-CardoSession {
    param(
        [Microsoft.PowerShell.Commands.WebRequestSession]$Session,
        [string]$BaseUrl,
        [string]$UserName,
        [string]$Password
    )

    $body = [System.Text.Encoding]::UTF8.GetBytes((@{
        userName = $UserName
        password = $Password
    } | ConvertTo-Json))

    $response = Invoke-WebRequest -UseBasicParsing `
        -Uri "$BaseUrl/api/auth/login" `
        -Method Post `
        -WebSession $Session `
        -Headers @{ 'X-Requested-With' = 'cardo-console' } `
        -ContentType 'application/json; charset=utf-8' `
        -Body $body

    $setCookie = [string]$response.Headers['Set-Cookie']
    $match = [regex]::Match($setCookie, 'cardo\.session=([^;]+)')
    if (-not $match.Success) {
        throw '登录响应没有返回 cardo.session Cookie。'
    }

    $hostName = ([Uri]$BaseUrl).Host
    $cookie = New-Object System.Net.Cookie('cardo.session', $match.Groups[1].Value, '/', $hostName)
    $cookie.Secure = $false
    $Session.Cookies.Add($cookie)

    return $response
}
