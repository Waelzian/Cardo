param(
    [string]$PanelBase = 'http://localhost:5080',
    [string]$IdpBase = 'http://localhost:5081',
    [switch]$SkipBuild,
    [switch]$BuildBackend
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$ok = 0

function Pass([string]$message) {
    Write-Host "  [ok] $message" -ForegroundColor Green
    $script:ok++
}

function Check([bool]$condition, [string]$message) {
    if ($condition) { Pass $message } else { throw "失败：$message" }
}

Write-Host '== Phase 6 前端与收口验收 =='

if (-not $SkipBuild) {
    Write-Host '==> 构建前端'
    Push-Location (Join-Path $repoRoot 'web')
    try {
        & npm run build
        if ($LASTEXITCODE -ne 0) { throw 'npm run build 失败' }
    } finally {
        Pop-Location
    }
    Pass 'npm run build（tsc + panel + portal）'

    if ($BuildBackend) {
        Write-Host '==> 构建后端（需先停止 Host/IdP）'
        & dotnet build (Join-Path $repoRoot 'Cardo.slnx') --disable-build-servers -v:minimal
        if ($LASTEXITCODE -ne 0) { throw 'dotnet build 失败' }
        Pass 'dotnet build --disable-build-servers'
    }
}

$panelIndex = Join-Path $repoRoot 'web/dist/panel/index.html'
$portalIndex = Join-Path $repoRoot 'web/dist/portal/index.html'
Check (Test-Path $panelIndex) 'web/dist/panel/index.html 存在'
Check (Test-Path $portalIndex) 'web/dist/portal/index.html 存在'

$panelHtml = Get-Content $panelIndex -Raw
$portalHtml = Get-Content $portalIndex -Raw
Check ($panelHtml -match 'cardo\.theme' -and ($panelHtml -match 'data-theme' -or $panelHtml -match 'dataset\.theme')) '面板首屏主题脚本'
Check ($portalHtml -match 'cardo\.theme' -and ($portalHtml -match 'data-theme' -or $portalHtml -match 'dataset\.theme')) '门户首屏主题脚本'

$panelCss = Get-ChildItem (Join-Path $repoRoot 'web/dist/panel/assets') -Filter '*.css' | Select-Object -First 1
Check ($null -ne $panelCss) '面板 CSS 产物存在'
$css = Get-Content $panelCss.FullName -Raw
Check ($css -match '--c-canvas') 'CSS 使用 --c-* 令牌'
Check ($css -notmatch '--f-bg') 'CSS 不再使用 --f-* 令牌'
Check ($css -notmatch 'identity-workspace') 'CSS 不再包含 identity-workspace'

Check ((Invoke-WebRequest -UseBasicParsing -TimeoutSec 5 "$PanelBase/health").StatusCode -eq 200) 'Control Plane /health'
Check ((Invoke-WebRequest -UseBasicParsing -TimeoutSec 5 "$IdpBase/health").StatusCode -eq 200) 'IdP /health'

$routes = @(
    '/overview', '/nodes', '/nodes/tasks', '/nodes/alerts', '/nodes/agent-updates',
    '/apps', '/deployments',
    '/gateway/registry', '/gateway/environments', '/gateway/applications', '/gateway/routes',
    '/gateway/upstreams', '/gateway/certificates', '/gateway/certificate-bindings',
    '/gateway/consumers', '/gateway/global-plugins', '/gateway/plugin-packs',
    '/gateway/native-resources', '/gateway/releases', '/gateway/drift',
    '/identity/users', '/identity/groups', '/identity/roles', '/identity/clients',
    '/identity/resources', '/identity/scopes', '/identity/signing-keys', '/identity/settings',
    '/audit', '/audit/observability', '/audit/realtime', '/settings'
)
foreach ($route in $routes) {
    $response = Invoke-WebRequest -UseBasicParsing -TimeoutSec 5 "$PanelBase$route"
    if ($response.StatusCode -ne 200) { throw "路由 $route 返回 $($response.StatusCode)" }
}
Pass "$($routes.Count) 条业务路由返回 200"

Write-Host ''
Write-Host '自动检查通过。请按 docs/重构-Phase6-UI与收口契约.md 第 4 节完成人工验收：'
Write-Host '  1. 日间/夜间切换；1024 模块菜单；390 抽屉。'
Write-Host '  2. 旧路由重定向：/servers、/apps/deployments、/security-audit、/certificates、/platform/settings。'
Write-Host '  3. 三条端到端路径与门户回归。'
