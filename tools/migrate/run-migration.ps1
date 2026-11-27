param(
    [string]$ContainerName = 'cardo-postgres',
    [string]$BootstrapUser = 'cardo',
    [string]$TargetDatabase = 'cardo',
    [string]$TargetUser = 'cardo',
    [string]$TargetPassword = 'cardo',
    [string]$LegacyDb = 'mc609',
    [string]$LegacyUser = 'mc609',
    [string]$LegacyPassword = 'mc609',
    [string]$LegacyHost = 'localhost',
    [int]$LegacyPort = 5432,
    [string]$LegacyKeysPath = 'D:\tmp\mc609-legacy-2026-11-21\src\Mc609.Host\data\keys',
    [string]$KeysPath = 'src\Cardo.Host\data\keys',
    [switch]$ResetTarget
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$podman = Join-Path $env:LOCALAPPDATA 'Programs\Podman\podman.exe'
if (-not (Test-Path $podman)) {
    throw "未找到 Podman：$podman。"
}

. (Join-Path $repoRoot 'tools\lib\DevSecrets.ps1')
$secrets = Read-CardoDevSecrets -RepoRoot $repoRoot
if ($secrets) {
    if ($TargetPassword -eq 'cardo') { $TargetPassword = $secrets['CARDO_DB_PASSWORD'] }
    if ($KeysPath -eq 'src\Cardo.Host\data\keys') { $KeysPath = $secrets['CARDO_KEYS_PATH'] }
    $env:DataProtection__CertificatePath = $secrets['CARDO_DP_CERT_PATH']
    $env:DataProtection__CertificatePassword = $secrets['CARDO_DP_CERT_PASSWORD']
}

function Invoke-Psql {
    param(
        [string]$Database,
        [string]$User,
        [string[]]$Arguments
    )

    & $podman exec $ContainerName psql -U $User -d $Database @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "psql 执行失败（库 $Database）。"
    }
}

$running = (& $podman ps --filter "name=^$ContainerName$" --format '{{.Names}}') -contains $ContainerName
if (-not $running) {
    throw "容器 $ContainerName 未运行，请先执行 tools/dev-up.ps1。"
}

Write-Host '检查目标角色与数据库...'
Invoke-Psql -Database 'postgres' -User $BootstrapUser -Arguments @(
    '-c', "DO `$`$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '$TargetUser') THEN CREATE ROLE $TargetUser LOGIN PASSWORD '$TargetPassword' SUPERUSER; END IF; END `$`$;"
)

if ($ResetTarget) {
    Write-Host "重建目标数据库 $TargetDatabase ..."
    Invoke-Psql -Database 'postgres' -User $BootstrapUser -Arguments @(
        '-c', "DROP DATABASE IF EXISTS $TargetDatabase WITH (FORCE);",
        '-c', "CREATE DATABASE $TargetDatabase OWNER $TargetUser;"
    )
}

$databaseExists = (& $podman exec $ContainerName psql -U $BootstrapUser -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$TargetDatabase'").Trim()
if ($databaseExists -ne '1') {
    Write-Host "创建目标数据库 $TargetDatabase ..."
    Invoke-Psql -Database 'postgres' -User $BootstrapUser -Arguments @(
        '-c', "CREATE DATABASE $TargetDatabase OWNER $TargetUser;"
    )
}

Write-Host '应用 Cardo 初始迁移...'
$env:CARDO_DESIGN_TIME_CONNECTION = "Host=localhost;Port=5432;Database=$TargetDatabase;Username=$TargetUser;Password=$TargetPassword"
& dotnet ef database update --project (Join-Path $repoRoot 'src\Cardo.Data') --no-build
if ($LASTEXITCODE -ne 0) {
    throw '数据库迁移失败。'
}

Write-Host '复制 IdP 核心数据...'
& $podman cp (Join-Path $PSScriptRoot '01-copy-identity.sql') "${ContainerName}:/tmp/01-copy-identity.sql"
Invoke-Psql -Database $TargetDatabase -User $TargetUser -Arguments @(
    '-v', "legacy_host=$LegacyHost",
    '-v', "legacy_port=$LegacyPort",
    '-v', "legacy_db=$LegacyDb",
    '-v', "legacy_user=$LegacyUser",
    '-v', "legacy_password=$LegacyPassword",
    '-f', '/tmp/01-copy-identity.sql'
)

Write-Host '重新保护签名私钥与 TOTP 密钥...'
& dotnet run --project (Join-Path $repoRoot 'tools\Cardo.Migrate') --no-build -- `
    --connection "Host=localhost;Port=5432;Database=$TargetDatabase;Username=$TargetUser;Password=$TargetPassword" `
    --legacy-keys (Resolve-Path $LegacyKeysPath) `
    --keys (Join-Path $repoRoot $KeysPath)
if ($LASTEXITCODE -ne 0) {
    throw '密钥重新保护失败。'
}

Write-Host '校验迁移结果...'
& $podman cp (Join-Path $PSScriptRoot '02-validate-identity.sql') "${ContainerName}:/tmp/02-validate-identity.sql"
Invoke-Psql -Database $TargetDatabase -User $TargetUser -Arguments @('-f', '/tmp/02-validate-identity.sql')

Write-Host '清理旧库访问对象...'
& $podman cp (Join-Path $PSScriptRoot '03-cleanup.sql') "${ContainerName}:/tmp/03-cleanup.sql"
Invoke-Psql -Database $TargetDatabase -User $TargetUser -Arguments @('-f', '/tmp/03-cleanup.sql')

Write-Host "迁移完成：$TargetDatabase（$TargetUser）。旧 Cookie 与令牌已失效，需要重新登录。"
