# 校验实时大屏的本地 GeoIP 文件；只读，不下载、不修改。
param(
    [string]$DataDirectory = 'deploy/geoip'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$directory = if ([System.IO.Path]::IsPathRooted($DataDirectory)) {
    $DataDirectory
} else {
    Join-Path $repoRoot $DataDirectory
}

$geoLite = Join-Path $directory 'GeoLite2-City.mmdb'
$ip2region = Join-Path $directory 'ip2region.xdb'
$ip2regionV4 = Join-Path $directory 'ip2region_v4.xdb'

if (-not (Test-Path $ip2region) -and (Test-Path $ip2regionV4)) {
    $ip2region = $ip2regionV4
}

$ok = $true

foreach ($file in @(
    @{ Path = $geoLite; Name = 'GeoLite2-City.mmdb'; MinBytes = 1MB },
    @{ Path = $ip2region; Name = 'ip2region.xdb / ip2region_v4.xdb'; MinBytes = 1MB }
)) {
    if (-not (Test-Path $file.Path)) {
        Write-Host "[MISS] $($file.Name) -> $($file.Path)" -ForegroundColor Red
        $ok = $false
        continue
    }

    $item = Get-Item $file.Path
    if ($item.Length -lt $file.MinBytes) {
        Write-Host "[WARN] $($file.Name) 只有 $([math]::Round($item.Length / 1MB, 1)) MB，可能不是完整数据。" -ForegroundColor Yellow
    }
    else {
        Write-Host "[ OK ] $($file.Name)  $([math]::Round($item.Length / 1MB, 1)) MB  $($item.FullName)" -ForegroundColor Green
    }
}

if (-not $ok) {
    Write-Host ''
    Write-Host '请把 GeoLite2-City.mmdb 与 ip2region.xdb 放到上述目录，或在 appsettings 中设置绝对路径：'
    Write-Host '  Observability:RealtimeMap:GeoLite2CityPath'
    Write-Host '  Observability:RealtimeMap:Ip2RegionPath'
    exit 1
}

Write-Host ''
Write-Host '文件存在。启动控制面后，用以下接口确认是否加载成功：'
Write-Host '  GET /api/observability/realtime-map/status  ->  geo.available / geo.error'
exit 0
