param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
$publish = Join-Path $RepoRoot 'deploy\out\identity-edge'

. (Join-Path $PSScriptRoot 'lib\DevSecrets.ps1')
$secrets = Initialize-CardoDevSecrets -RepoRoot $RepoRoot
$keys = $secrets['CARDO_KEYS_PATH']
$certificate = $secrets['CARDO_DP_CERT_PATH']
$connection = Get-CardoConnectionString -Secrets $secrets -HostName 'cardo-postgres' -Database 'cardo'
$idpConnection = Get-CardoConnectionString -Secrets $secrets -HostName 'cardo-postgres' -Database 'cardo_idp'

if (-not (Test-Path $keys)) {
    throw "找不到 Data Protection 密钥目录：$keys。请先启动 Host 或运行 tools/dev-secrets.ps1。"
}

if (-not (Test-Path $certificate)) {
    throw "找不到 Data Protection 证书：$certificate。"
}

Write-Host '发布 IdentityEdge ...'
& dotnet publish (Join-Path $RepoRoot 'src\Cardo.IdentityEdge\Cardo.IdentityEdge.csproj') -c Release -o $publish --nologo | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw 'IdentityEdge 发布失败。'
}

Write-Host '重建 identity-edge 容器 ...'
& $podman rm -f cardo-identity-edge *> $null

# aspnet:10.0 默认缺少 Npgsql 需要的 GSSAPI 运行库；用本地运行镜像补齐。
$edgeImage = 'cardo-identity-edge-runtime:local'
Write-Host '构建 IdentityEdge 运行镜像 ...'
& $podman build -t $edgeImage -f (Join-Path $RepoRoot 'deploy\identity-edge\Dockerfile') (Join-Path $RepoRoot 'deploy\identity-edge')
if ($LASTEXITCODE -ne 0) {
    throw 'IdentityEdge 运行镜像构建失败。'
}

# 宿主机只发布到回环；容器网络内部仍是 identity-edge:5081。
# 敏感值经宿主机环境变量注入（-e NAME 不带值），不出现在进程参数中。
$env:ConnectionStrings__Default = $connection
$env:ConnectionStrings__Idp = $idpConnection
$env:Idp__Issuer = 'http://localhost:5081'
$env:DataProtection__CertificatePassword = $secrets['CARDO_DP_CERT_PASSWORD']
$env:IdentityEdge__EdgeSharedKey = $secrets['CARDO_EDGE_KEY']

try {
    & $podman create --name cardo-identity-edge `
        --network cardo --network-alias identity-edge `
        -p 127.0.0.1:5082:5081 `
        -w /app `
        --entrypoint dotnet `
        -e ConnectionStrings__Default `
        -e ConnectionStrings__Idp `
        -e Idp__Issuer `
        -e 'DataProtection__KeysPath=/app/keys' `
        -e 'DataProtection__CertificatePath=/app/dp-protection.pfx' `
        -e DataProtection__CertificatePassword `
        -e 'IdentityEdge__ListenAddress=0.0.0.0' `
        -e 'IdentityEdge__ListenPort=5081' `
        -e IdentityEdge__EdgeSharedKey `
        -e 'DOTNET_EnableDiagnostics=0' `
        $edgeImage Cardo.IdentityEdge.dll | Out-Null
}
finally {
    Remove-Item Env:ConnectionStrings__Default -ErrorAction SilentlyContinue
    Remove-Item Env:ConnectionStrings__Idp -ErrorAction SilentlyContinue
    Remove-Item Env:Idp__Issuer -ErrorAction SilentlyContinue
    Remove-Item Env:DataProtection__CertificatePassword -ErrorAction SilentlyContinue
    Remove-Item Env:IdentityEdge__EdgeSharedKey -ErrorAction SilentlyContinue
}

& $podman cp "$publish\." cardo-identity-edge:/app
& $podman cp "$keys\." cardo-identity-edge:/app/keys
& $podman cp $certificate cardo-identity-edge:/app/dp-protection.pfx
& $podman start cardo-identity-edge | Out-Null

for ($i = 0; $i -lt 60; $i++) {
    $status = & curl.exe -s -m 2 -o NUL -w '%{http_code}' 'http://127.0.0.1:5082/health' 2>$null
    if ($LASTEXITCODE -eq 0 -and $status -eq '200') {
        Write-Host 'IdentityEdge 已就绪：容器内 identity-edge:5081，宿主机 127.0.0.1:5082'
        exit 0
    }

    Start-Sleep -Seconds 1
}

& $podman logs --tail 40 cardo-identity-edge
throw 'IdentityEdge 启动超时。'
