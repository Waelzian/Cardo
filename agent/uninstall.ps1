param(
    [switch]$Purge
)

$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw '请以管理员身份运行 uninstall.ps1。'
}

$service = Get-Service -Name CardoAgent -ErrorAction SilentlyContinue
if ($service) {
    if ($service.Status -ne 'Stopped') {
        Stop-Service -Name CardoAgent -Force
    }
    sc.exe delete CardoAgent | Out-Null
}

if ($Purge) {
    Remove-Item -Recurse -Force 'C:\ProgramData\Cardo\Agent' -ErrorAction SilentlyContinue
    Write-Host '服务与数据目录均已删除。'
} else {
    Write-Host '服务已删除；数据目录 C:\ProgramData\Cardo\Agent 保留。'
}
