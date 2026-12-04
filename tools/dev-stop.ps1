param(
    [switch]$IncludeContainers
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$logDir = Join-Path $env:TEMP 'cardo-dev'
$statePath = Join-Path $logDir 'state.json'

function Stop-App([string]$Name, $ProcessId) {
    if (-not $ProcessId) {
        return
    }

    $process = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if (-not $process) {
        return
    }

    if ($process.ProcessName -notin @('Cardo.Host', 'Cardo.IdpHost', 'Cardo.IdentityEdge')) {
        Write-Warning "PID $ProcessId is '$($process.ProcessName)', not $Name; skipped."
        return
    }

    Write-Host "==> Stopping $Name (PID $ProcessId)"
    Stop-Process -Id $ProcessId -Force
}

if (Test-Path $statePath) {
    try {
        $state = Get-Content $statePath -Raw | ConvertFrom-Json
        Stop-App 'IdentityEdge' $state.edge
        Stop-App 'Cardo IdP' $state.idp
        Stop-App 'control panel' $state.host
    }
    catch {
        Write-Warning "Could not read $statePath : $($_.Exception.Message)"
    }

    Remove-Item $statePath -Force -ErrorAction SilentlyContinue
}
else {
    Write-Host '==> No recorded app processes.'
}

if ($IncludeContainers) {
    $podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
    if (-not (Test-Path $podman)) {
        throw "Podman not found: $podman"
    }

    $containers = & $podman ps --filter 'name=^cardo-' --format '{{.Names}}'
    foreach ($name in $containers) {
        Write-Host "==> Stopping container $name"
        & $podman stop $name | Out-Null
    }
}

Write-Host 'Done.'
