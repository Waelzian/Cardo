param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$Force
)

# 生成或复用 deploy/secrets 下的本地密钥与 Data Protection 证书。
# 脚本入口；实际逻辑在 tools/lib/DevSecrets.ps1。

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

. (Join-Path $PSScriptRoot 'lib\DevSecrets.ps1')

$secrets = Initialize-CardoDevSecrets -RepoRoot $RepoRoot -Force:$Force
$directory = Get-CardoDevSecretsDirectory $RepoRoot

Write-Host ''
Write-Host "本地密钥已就绪：$directory"
Write-Host '  dev.env              APISIX / 边缘 / 数据库 / 证书口令'
Write-Host '  keys/                Data Protection 密钥环'
Write-Host '  dp-protection.pfx    Data Protection 证书'
Write-Host ''
Write-Host "证书路径：$($secrets['CARDO_DP_CERT_PATH'])"
Write-Host '这些文件已加入 .gitignore，不会提交。'
