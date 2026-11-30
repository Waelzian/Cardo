param(
    [string]$Database = 'cardo',
    [string]$Resource = 'urn:cardo:resource:orders',
    [string]$Scope = 'orders.read'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    throw "未找到 Podman：$podman。请先安装 Podman Desktop。"
}

$adminBase = 'http://127.0.0.1:9180/apisix/admin'

. (Join-Path $PSScriptRoot 'lib\DevSecrets.ps1')
$secrets = Initialize-CardoDevSecrets -RepoRoot $repoRoot
$adminKey = $secrets['CARDO_ADMIN_KEY']
$upstreamId = 'cardo-echo'

function Invoke-AdminApi([string]$Method, [string]$Path, $Body) {
    $parameters = @{
        Uri         = "$adminBase/$Path"
        Method      = $Method
        Headers     = @{ 'X-API-KEY' = $adminKey }
        ContentType = 'application/json'
        ErrorAction = 'Stop'
    }

    if ($null -ne $Body) {
        $parameters.Body = $Body | ConvertTo-Json -Depth 10 -Compress
    }

    Invoke-RestMethod @parameters | Out-Null
}

Write-Host '登记 APISIX 上游与路由...'

Invoke-AdminApi 'PUT' "upstreams/$upstreamId" @{
    type  = 'roundrobin'
    nodes = @{ 'cardo-upstream-echo:8080' = 1 }
}

Invoke-AdminApi 'PUT' 'routes/cardo-edge-orders' @{
    name        = 'cardo-edge-orders'
    uri         = '/edge/orders/*'
    methods     = @('GET', 'POST', 'PUT', 'DELETE', 'PATCH')
    upstream_id = $upstreamId
    plugins     = @{
        'proxy-rewrite' = @{
            headers = @{ remove = @('X-Cardo-Route-Id') }
        }
        'forward-auth' = @{
            uri               = 'http://cardo-identity-edge:5081/internal/authorize'
            request_method    = 'POST'
            request_headers   = @('Authorization')
            extra_headers     = @{
                'X-Cardo-Route-Id' = '$route_id'
                'X-Cardo-Edge-Key' = $secrets['CARDO_EDGE_KEY']
            }
            upstream_headers  = @('Authorization')
            status_on_error   = 503
            allow_degradation = $false
            timeout           = 3000
            keepalive         = $true
        }
    }
}

Invoke-AdminApi 'PUT' 'routes/cardo-edge-public' @{
    name        = 'cardo-edge-public'
    uri         = '/edge/public/*'
    methods     = @('GET')
    upstream_id = $upstreamId
    plugins     = @{
        'proxy-rewrite' = @{
            headers = @{ remove = @('Authorization', 'X-Cardo-Route-Id') }
        }
    }
}

Invoke-AdminApi 'PUT' 'routes/cardo-edge-session' @{
    name        = 'cardo-edge-session'
    uri         = '/edge/session/*'
    methods     = @('GET')
    upstream_id = $upstreamId
    plugins     = @{
        'proxy-rewrite' = @{
            headers = @{ remove = @('Authorization', 'X-Cardo-Route-Id') }
        }
    }
}

Write-Host '写入边缘路由策略...'
$sql = @"
INSERT INTO gateway.route_policies (route_id, protection, resource_identifier, required_scopes, enabled, updated_at)
VALUES
    ('cardo-edge-orders', 'bearer', '$Resource', '$Scope', true, now()),
    ('cardo-edge-public', 'anonymous', NULL, '', true, now()),
    ('cardo-edge-session', 'session', NULL, '', true, now())
ON CONFLICT (route_id) DO UPDATE
SET protection = EXCLUDED.protection,
    resource_identifier = EXCLUDED.resource_identifier,
    required_scopes = EXCLUDED.required_scopes,
    enabled = EXCLUDED.enabled,
    updated_at = now();
"@

& $podman exec cardo-postgres psql -U cardo -d $Database -v ON_ERROR_STOP=1 -c $sql | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw '写入 gateway.route_policies 失败。'
}

Write-Host ''
Write-Host '边缘演示资源已就绪：'
Write-Host '  bearer 路由   GET  http://127.0.0.1:9080/edge/orders/1   （forward-auth，上游返回内部 JWT）'
Write-Host '  匿名路由     GET  http://127.0.0.1:9080/edge/public/x   （移除 Authorization）'
Write-Host '  session 路由  GET  http://127.0.0.1:9080/edge/session/x  （移除 Authorization）'
Write-Host ''
Write-Host '验收要点：'
Write-Host '  1. 无令牌访问 bearer 路由应返回 401。'
Write-Host '  2. 用 aud 不匹配或 Scope 不足的令牌访问应返回 401/403。'
Write-Host "  3. 用 resource=$Resource、scope=$Scope 的 opaque 令牌访问，上游应收到 eyJ... 内部 JWT，tokenKind=jwt。"
Write-Host '  4. 撤销 opaque 令牌后再次访问应返回 401。'
Write-Host '  5. anonymous/session 路由的上游 tokenKind 应为 none。'
