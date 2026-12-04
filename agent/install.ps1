param(
    [Parameter(Mandatory = $true)][string]$Panel,
    [Parameter(Mandatory = $true)][string]$Token,
    [Parameter(Mandatory = $true)][string]$ServerCertSha256,
    [string]$Name = $env:COMPUTERNAME,
    [string[]]$FilesRoots = @(),
    [string]$DataDir = 'C:\ProgramData\Cardo\Agent'
)

$ErrorActionPreference = 'Stop'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw '请以管理员身份运行 install.ps1。'
}

$binary = Join-Path $PSScriptRoot 'cardo-agent.exe'
if (-not (Test-Path $binary)) {
    throw "缺少 cardo-agent.exe：$binary"
}

New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
$configPath = Join-Path $DataDir 'agent.json'

if (-not (Test-Path $configPath)) {
    if ([string]::IsNullOrWhiteSpace($Token)) {
        throw '首次安装必须提供 -Token。'
    }

    & $binary enroll --role server --panel $Panel --token $Token `
        --name $Name --server-cert-sha256 $ServerCertSha256 --data-dir $DataDir
    if ($LASTEXITCODE -ne 0) {
        throw "入网失败，退出码 $LASTEXITCODE。"
    }
}

if ($FilesRoots.Count -gt 0) {
    $config = Get-Content $configPath -Raw | ConvertFrom-Json
    $config | Add-Member -NotePropertyName filesRoots -NotePropertyValue $FilesRoots -Force
    # Go 的 json 解码不接受 UTF-8 BOM：显式写入无 BOM 的 UTF-8。
    [System.IO.File]::WriteAllText(
        $configPath,
        ($config | ConvertTo-Json -Depth 8),
        (New-Object System.Text.UTF8Encoding($false)))
}

$existing = Get-Service -Name CardoAgent -ErrorAction SilentlyContinue
if ($existing) {
    if ($existing.Status -ne 'Stopped') {
        Stop-Service -Name CardoAgent -Force
    }
    sc.exe delete CardoAgent | Out-Null
    Start-Sleep -Seconds 2
}

$binPath = "`"$binary`" run --data-dir `"$DataDir`""
New-Service -Name CardoAgent -BinaryPathName $binPath `
    -DisplayName 'Cardo Server Agent' `
    -Description 'Cardo 服务器代理：遥测、服务控制、文件与终端。' `
    -StartupType Automatic | Out-Null

Start-Service -Name CardoAgent
Write-Host "CardoAgent 已安装并启动；数据目录 $DataDir"
Write-Host "文件根目录：$([string]::Join('; ', $FilesRoots))（为空表示拒绝所有文件访问）"
