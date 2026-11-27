param(
    [string]$Database = 'cardo',
    [int]$EdgePort = 5081,
    [int]$EchoPort = 5090
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    throw "未找到 Podman：$podman。请先安装 Podman Desktop。"
}

$image = 'mcr.microsoft.com/dotnet/aspnet:10.0'
$outRoot = Join-Path $repoRoot 'deploy\out'
$edgeOut = Join-Path $outRoot 'identity-edge'
$echoOut = Join-Path $outRoot 'upstream-echo'

. (Join-Path $PSScriptRoot 'lib\DevSecrets.ps1')
$secrets = Initialize-CardoDevSecrets -RepoRoot $repoRoot
$keysPath = $secrets['CARDO_KEYS_PATH']
$certificatePath = $secrets['CARDO_DP_CERT_PATH']
$connection = Get-CardoConnectionString -Secrets $secrets -HostName 'cardo-postgres' -Database $Database

if (-not (Test-Path $keysPath)) {
    throw "未找到 Data Protection 密钥环：$keysPath。请先启动一次 Cardo.Host。"
}

Write-Host '发布 IdentityEdge 与示例上游...'
& dotnet publish (Join-Path $repoRoot 'src\Cardo.IdentityEdge') -c Release -o $edgeOut | Out-Null
& dotnet publish (Join-Path $repoRoot 'samples\upstream-echo') -c Release -o $echoOut | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw '发布失败。'
}

if (-not ((& $podman images --format '{{.Repository}}:{{.Tag}}') -contains $image)) {
    Write-Host "拉取运行时镜像 $image ..."
    & $podman pull $image | Out-Null
}

if (-not ((& $podman network ls --format '{{.Name}}') -contains 'cardo')) {
    throw '未找到 cardo 容器网络，请先运行 tools/dev-up.ps1。'
}

# 边缘控制器需要从容器网络访问 PostgreSQL；只在未连接时执行，避免 podman 把“已连接”写到 stderr。
$networks = & $podman inspect cardo-postgres --format '{{range $name, $value := .NetworkSettings.Networks}}{{$name}} {{end}}'
if ($networks -notmatch '\bcardo\b') {
    & $podman network connect cardo cardo-postgres | Out-Null
}

foreach ($name in @('cardo-identity-edge', 'cardo-upstream-echo')) {
    if ((& $podman ps -a --filter "name=^$name$" --format '{{.Names}}') -contains $name) {
        & $podman rm -f $name | Out-Null
    }
}

Write-Host '启动示例上游 cardo-upstream-echo ...'
& $podman run -d --name cardo-upstream-echo --network cardo `
    -p "127.0.0.1:${EchoPort}:8080" `
    -v "${echoOut}:/app:ro" `
    -w /app `
    -e Echo__ListenAddress=0.0.0.0 `
    -e Echo__ListenPort=8080 `
    $image dotnet upstream-echo.dll | Out-Null

Write-Host '启动身份边缘 cardo-identity-edge ...'
& $podman run -d --name cardo-identity-edge --network cardo `
    -p "127.0.0.1:${EdgePort}:5081" `
    -v "${edgeOut}:/app:ro" `
    -v "${keysPath}:/app/data/keys:ro" `
    -v "${certificatePath}:/app/dp-protection.pfx:ro" `
    -w /app `
    -e IdentityEdge__ListenAddress=0.0.0.0 `
    -e IdentityEdge__ListenPort=5081 `
    -e DataProtection__KeysPath=/app/data/keys `
    -e DataProtection__CertificatePath=/app/dp-protection.pfx `
    -e "DataProtection__CertificatePassword=$($secrets['CARDO_DP_CERT_PASSWORD'])" `
    -e "IdentityEdge__EdgeSharedKey=$($secrets['CARDO_EDGE_KEY'])" `
    -e "ConnectionStrings__Default=$connection" `
    $image dotnet Cardo.IdentityEdge.dll | Out-Null

Write-Host '等待身份边缘就绪...'
$ready = $false
for ($i = 0; $i -lt 60; $i++) {
    $status = & curl.exe -s -m 2 -o NUL -w '%{http_code}' "http://127.0.0.1:${EdgePort}/health" 2>$null
    if ($LASTEXITCODE -eq 0 -and $status -eq '200') {
        $ready = $true
        break
    }

    Start-Sleep -Seconds 1
}

if (-not $ready) {
    throw "身份边缘启动超时，请查看 podman logs cardo-identity-edge。"
}

Write-Host ''
Write-Host '身份边缘与示例上游已就绪：'
Write-Host "  IdentityEdge   容器 cardo-identity-edge，宿主机 http://127.0.0.1:${EdgePort}"
Write-Host "  示例上游        容器 cardo-upstream-echo，宿主机 http://127.0.0.1:${EchoPort}"
Write-Host '  下一步：powershell -ExecutionPolicy Bypass -File tools/m1-edge-demo.ps1'
