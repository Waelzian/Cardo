param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
$publish = Join-Path $RepoRoot 'deploy\out\identity-edge'
$keys = Join-Path $RepoRoot 'src\Cardo.Host\data\keys'

if (-not (Test-Path $keys)) {
    throw "找不到 Data Protection 密钥目录：$keys"
}

Write-Host '发布 IdentityEdge ...'
& dotnet publish (Join-Path $RepoRoot 'src\Cardo.IdentityEdge\Cardo.IdentityEdge.csproj') -c Release -o $publish --nologo | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw 'IdentityEdge 发布失败。'
}

Write-Host '重建 identity-edge 容器 ...'
& $podman rm -f cardo-identity-edge *> $null

& $podman create --name cardo-identity-edge `
    --network cardo --network-alias identity-edge `
    -p 5082:5081 `
    -w /app `
    --entrypoint dotnet `
    -e 'ConnectionStrings__Default=Host=cardo-postgres;Port=5432;Database=cardo;Username=cardo;Password=cardo' `
    -e 'DataProtection__KeysPath=/app/keys' `
    -e 'IdentityEdge__ListenAddress=0.0.0.0' `
    -e 'IdentityEdge__ListenPort=5081' `
    -e 'IdentityEdge__EdgeSharedKey=cardo-dev-edge-key' `
    -e 'DOTNET_EnableDiagnostics=0' `
    mcr.microsoft.com/dotnet/aspnet:10.0 Cardo.IdentityEdge.dll | Out-Null

& $podman cp "$publish\." cardo-identity-edge:/app
& $podman cp "$keys\." cardo-identity-edge:/app/keys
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
