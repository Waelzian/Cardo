param(
    [string]$Output = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$agentDir = Join-Path $repoRoot 'agent'
if (-not $Output) {
    $Output = Join-Path $agentDir 'bin\cardo-agent.exe'
}
$outputDir = Split-Path -Parent $Output
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

# 本机 Go 1.27.3 的标准库不完整；固定 1.25.5 工具链，CI/其他机器可按需覆盖。
if (-not $env:GOTOOLCHAIN) {
    $env:GOTOOLCHAIN = 'go1.25.5'
}

Push-Location $agentDir
try {
    & go build -o $Output ./cmd/cardo-agent
    if ($LASTEXITCODE -ne 0) {
        throw "go build failed with exit code $LASTEXITCODE"
    }
    Write-Host "agent built: $Output"
}
finally {
    Pop-Location
}
