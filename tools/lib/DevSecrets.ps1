##########################################################################
# Cardo 本地密钥集中管理。
# 所有脚本通过本文件读取 deploy/secrets/dev.env，避免把可用密钥写进仓库。
# 由 tools/dev-secrets.ps1 首次生成；幂等，已存在则复用。
##########################################################################

function New-CardoRandomKey {
    param([int]$Bytes = 32)

    $buffer = New-Object byte[] $Bytes
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $rng.GetBytes($buffer)
    }
    finally {
        $rng.Dispose()
    }
    # base64url：只含字母/数字/-/_，避免纯数字被 APISIX 当成 number，也便于放进连接串。
    return [Convert]::ToBase64String($buffer).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

function Get-CardoDevSecretsDirectory {
    param([string]$RepoRoot)
    return Join-Path $RepoRoot 'deploy\secrets'
}

function Read-CardoDevSecrets {
    param([string]$RepoRoot)

    $path = Join-Path (Get-CardoDevSecretsDirectory $RepoRoot) 'dev.env'
    if (-not (Test-Path $path)) {
        return $null
    }

    $values = @{}
    foreach ($line in Get-Content -Path $path) {
        if ($line -match '^\s*([A-Za-z0-9_]+)\s*=\s*(.*)\s*$') {
            $values[$Matches[1]] = $Matches[2]
        }
    }

    return $values
}

function Ensure-CardoDataProtectionCertificate {
    param(
        [string]$CertificatePath,
        [string]$Password
    )

    if (Test-Path $CertificatePath) {
        return
    }

    $command = Get-Command New-SelfSignedCertificate -ErrorAction SilentlyContinue
    if (-not $command) {
        throw '缺少 New-SelfSignedCertificate（请在 Windows PowerShell 5.1 下运行，或手工提供 deploy/secrets/dp-protection.pfx）。'
    }

    Write-Host '生成 Data Protection 自签名证书...'
    $secure = ConvertTo-SecureString -String $Password -AsPlainText -Force
    $certificate = New-SelfSignedCertificate `
        -Subject 'CN=Cardo DataProtection' `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -KeyAlgorithm RSA `
        -KeyLength 2048 `
        -KeyExportPolicy Exportable `
        -NotAfter (Get-Date).AddYears(10)

    Export-PfxCertificate -Cert $certificate -FilePath $CertificatePath -Password $secure | Out-Null
    # 只保留 PFX，私钥不留在用户证书存储里。
    Remove-Item -Path ("Cert:\CurrentUser\My\" + $certificate.Thumbprint) -Force
}

function Initialize-CardoDevSecrets {
    param(
        [string]$RepoRoot,
        [switch]$Force
    )

    $directory = Get-CardoDevSecretsDirectory $RepoRoot
    $keysDirectory = Join-Path $directory 'keys'
    $envPath = Join-Path $directory 'dev.env'
    $certificatePath = Join-Path $directory 'dp-protection.pfx'

    New-Item -ItemType Directory -Force -Path $directory, $keysDirectory | Out-Null

    $values = $null
    if (-not $Force) {
        $values = Read-CardoDevSecrets $RepoRoot
    }

    if (-not $values) {
        Write-Host '生成本地开发密钥（deploy/secrets/dev.env）...'
        $values = [ordered]@{
            CARDO_DB_PASSWORD        = New-CardoRandomKey 24
            CARDO_ADMIN_KEY          = 'cardo-dev-admin-' + (New-CardoRandomKey 18)
            CARDO_VIEWER_KEY         = 'cardo-dev-viewer-' + (New-CardoRandomKey 18)
            CARDO_ADMIN_KEY_B        = 'cardo-dev-admin-b-' + (New-CardoRandomKey 18)
            CARDO_VIEWER_KEY_B       = 'cardo-dev-viewer-b-' + (New-CardoRandomKey 18)
            CARDO_REDIS_PASSWORD     = New-CardoRandomKey 24
            CARDO_CLICKHOUSE_PASSWORD = New-CardoRandomKey 24
            CARDO_IDP_INTERNAL_TOKEN = 'cardo-dev-idp-internal-' + (New-CardoRandomKey 24)
            CARDO_PANEL_CLIENT_SECRET = 'cardo-dev-panel-' + (New-CardoRandomKey 24)
            CARDO_BREAK_GLASS_PASSWORD = 'CardoBG!' + (New-CardoRandomKey 12)
            CARDO_DP_CERT_PASSWORD   = New-CardoRandomKey 24
            CARDO_KEYS_PATH          = $keysDirectory
            CARDO_DP_CERT_PATH       = $certificatePath
            CARDO_ETCD_ROOT_PASSWORD = New-CardoRandomKey 24
            CARDO_DEMO_PASSWORD      = 'CardoDemo!2026'
        }

        $lines = foreach ($key in $values.Keys) {
            "$key=$($values[$key])"
        }
        Set-Content -Path $envPath -Value $lines -Encoding ASCII
    }
    else {
        # 兼容旧 dev.env：补齐 etcd 与演示账号所需键，避免脚本再内置默认口令。
        $extras = [ordered]@{
            CARDO_ETCD_ROOT_PASSWORD = New-CardoRandomKey 24
            CARDO_DEMO_PASSWORD      = 'CardoDemo!2026'
            CARDO_REDIS_PASSWORD     = New-CardoRandomKey 24
            CARDO_CLICKHOUSE_PASSWORD = New-CardoRandomKey 24
            CARDO_IDP_INTERNAL_TOKEN = 'cardo-dev-idp-internal-' + (New-CardoRandomKey 24)
            CARDO_PANEL_CLIENT_SECRET = 'cardo-dev-panel-' + (New-CardoRandomKey 24)
            CARDO_BREAK_GLASS_PASSWORD = 'CardoBG!' + (New-CardoRandomKey 12)
        }
        $dirty = $false

        foreach ($key in $extras.Keys) {
            if (-not $values.Contains($key) -or [string]::IsNullOrWhiteSpace($values[$key])) {
                $values[$key] = $extras[$key]
                $dirty = $true
            }
        }

        if ($dirty) {
            $lines = foreach ($key in $values.Keys) {
                "$key=$($values[$key])"
            }
            Set-Content -Path $envPath -Value $lines -Encoding ASCII
        }
    }

    Ensure-CardoDataProtectionCertificate `
        -CertificatePath $values['CARDO_DP_CERT_PATH'] `
        -Password $values['CARDO_DP_CERT_PASSWORD']

    # 一次性迁移：旧位置已有密钥环且新位置为空时复制过来，保证历史 TOTP/签名密文仍可解密。
    # 旧 XML 是迁移前的明文产物；新生成的密钥由证书保护，旧文件随轮换淘汰。
    $legacyKeys = Join-Path $RepoRoot 'src\Cardo.Host\data\keys'
    $hasKeys = Get-ChildItem -Path $keysDirectory -Filter 'key-*.xml' -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $hasKeys -and (Test-Path $legacyKeys)) {
        $legacyFiles = Get-ChildItem -Path $legacyKeys -Filter 'key-*.xml' -ErrorAction SilentlyContinue
        if ($legacyFiles) {
            Write-Host "迁移旧 Data Protection 密钥环：$legacyKeys -> $keysDirectory"
            Copy-Item -Path (Join-Path $legacyKeys '*.xml') -Destination $keysDirectory
        }
    }

    return $values
}

function Get-CardoConnectionString {
    param(
        [hashtable]$Secrets,
        [string]$Database = 'cardo',
        [string]$HostName = 'localhost',
        [int]$Port = 5432
    )

    return "Host=$HostName;Port=$Port;Database=$Database;Username=cardo;Password=$($Secrets['CARDO_DB_PASSWORD'])"
}
