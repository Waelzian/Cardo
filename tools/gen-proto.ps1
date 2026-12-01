param(
    [string]$ProtoRoot = '',
    [string]$OutDir = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $ProtoRoot) { $ProtoRoot = Join-Path $repoRoot 'proto' }
if (-not $OutDir) { $OutDir = Join-Path $repoRoot 'agent' }

if (-not $env:GOTOOLCHAIN) {
    $env:GOTOOLCHAIN = 'go1.25.5'
}

# protoc 来自 Grpc.Tools NuGet 包（已由 Cardo.ServerControl 的 Grpc.Tools 引用还原）。
$nugetRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else {
    Join-Path $env:USERPROFILE '.nuget\packages'
}

$protoc = Get-ChildItem -Path (Join-Path $nugetRoot 'grpc.tools') -Recurse -Filter 'protoc.exe' `
    -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match 'windows_x64' } |
    Sort-Object FullName -Descending |
    Select-Object -First 1

if (-not $protoc) {
    throw "找不到 protoc.exe；请先执行 dotnet restore 还原 Grpc.Tools。"
}

$gopath = (& go env GOPATH).Trim()
if ($LASTEXITCODE -ne 0 -or -not $gopath) {
    throw "读取 GOPATH 失败。"
}
$goBin = Join-Path $gopath 'bin'

$plugins = @{
    'protoc-gen-go'      = 'google.golang.org/protobuf/cmd/protoc-gen-go@v1.36.12'
    'protoc-gen-go-grpc' = 'google.golang.org/grpc/cmd/protoc-gen-go-grpc@v1.5.1'
}

foreach ($name in $plugins.Keys) {
    $exe = Join-Path $goBin "$name.exe"
    if (-not (Test-Path $exe)) {
        Write-Host "安装 $name..."
        & go install $plugins[$name]
        if ($LASTEXITCODE -ne 0) {
            throw "go install $($plugins[$name]) 失败。"
        }
    }
}

$protoFile = Join-Path $ProtoRoot 'cardo/agent/v1/agent.proto'
if (-not (Test-Path $protoFile)) {
    throw "proto 文件不存在：$protoFile"
}

New-Item -ItemType Directory -Force -Path (Join-Path $OutDir 'internal/proto/agentv1') | Out-Null

& $protoc.FullName `
    "--plugin=protoc-gen-go=$(Join-Path $goBin 'protoc-gen-go.exe')" `
    "--plugin=protoc-gen-go-grpc=$(Join-Path $goBin 'protoc-gen-go-grpc.exe')" `
    "-I" $ProtoRoot `
    "--go_out=$OutDir" "--go_opt=module=cardo-agent" `
    "--go-grpc_out=$OutDir" "--go-grpc_opt=module=cardo-agent" `
    'cardo/agent/v1/agent.proto'

if ($LASTEXITCODE -ne 0) {
    throw "protoc 生成失败，退出码 $LASTEXITCODE。"
}

Write-Host "Go proto 已生成：$OutDir/internal/proto/agentv1"
