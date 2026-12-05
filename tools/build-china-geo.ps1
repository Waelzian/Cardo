# 生成实时大屏所需的中国省市坐标与地图 GeoJSON。
# 数据源：DataV GeoAtlas areas_v3（省级 100000_full.json + 各省 _full.json）；
# 世界地图：Natural Earth 110m admin-0（公有领域）。
# 只在需要更新边界/坐标时运行；运行结果提交到仓库，不在运行时下载。
param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$BoundBase = 'https://geo.datav.aliyun.com/areas_v3/bound',
    [string]$WorldUrl = 'https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson/ne_110m_admin_0_countries.geojson'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$geoDir = Join-Path $RepoRoot 'src/Cardo.Observability/RealtimeMap/Geo'
$publicGeo = Join-Path $RepoRoot 'web/public/geo'
New-Item -ItemType Directory -Force -Path $geoDir, $publicGeo | Out-Null

# ip2region 的城市名会省略民族全称（如「湘西」「黔东南」），这里按常见民族名还原简称。
$ethnicMarkers = @(
    '蒙古族', '蒙古', '藏族', '藏', '羌族', '羌', '彝族', '彝', '苗族', '苗',
    '侗族', '侗', '土家族', '土家', '白族', '白', '傣族', '傣', '景颇族', '景颇',
    '傈僳族', '傈僳', '哈尼族', '哈尼', '壮族', '壮', '回族', '回', '朝鲜族', '朝鲜',
    '柯尔克孜族', '柯尔克孜', '哈萨克族', '哈萨克', '维吾尔族', '维吾尔', '布依族', '布依',
    '土族', '土', '撒拉族', '撒拉', '纳西族', '纳西', '拉祜族', '拉祜', '佤族', '佤',
    '德昂族', '德昂', '布朗族', '布朗', '怒族', '怒', '独龙族', '独龙', '普米族', '普米',
    '瑶族', '瑶', '畲族', '畲', '黎族', '黎', '水族', '水', '仡佬族', '仡佬',
    '仫佬族', '仫佬', '毛南族', '毛南', '京族', '京', '达斡尔族', '达斡尔',
    '鄂温克族', '鄂温克', '鄂伦春族', '鄂伦春', '赫哲族', '赫哲', '锡伯族', '锡伯',
    '满族', '满', '俄罗斯族', '俄罗斯', '塔吉克族', '塔吉克', '塔塔尔族', '塔塔尔',
    '乌孜别克族', '乌孜别克', '裕固族', '裕固', '保安族', '保安', '东乡族', '东乡',
    '门巴族', '门巴', '珞巴族', '珞巴', '基诺族', '基诺', '阿昌族', '阿昌'
) | Sort-Object -Unique | Sort-Object Length -Descending
$ethnicPattern = ($ethnicMarkers | ForEach-Object { [regex]::Escape($_) }) -join '|'

function Get-CityShortName([string]$Name) {
    $short = $Name -replace '特别行政区$', '' -replace '市$', '' -replace '地区$', '' -replace '盟$', ''
    if ($short -match "^(?<stem>.*?)(?:$ethnicPattern)+自治州$") {
        $short = $Matches['stem']
    }
    elseif ($short -match '^(?<stem>.*?)自治州$') {
        $short = $Matches['stem']
    }
    elseif ($short -match '^(?<stem>.*?)自治县$') {
        $short = $Matches['stem']
    }

    return $short
}

function Get-ProvinceShortName([string]$Name) {
    return $Name `
        -replace '维吾尔自治区$', '' `
        -replace '壮族自治区$', '' `
        -replace '回族自治区$', '' `
        -replace '自治区$', '' `
        -replace '特别行政区$', '' `
        -replace '省$', '' `
        -replace '市$', ''
}

function Read-Center($Properties) {
    $center = $Properties.center
    if ($null -eq $center -or $center.Count -lt 2) {
        $center = $Properties.centroid
    }

    if ($null -eq $center -or $center.Count -lt 2) {
        return $null
    }

    return @([double]$center[0], [double]$center[1])
}

Write-Host '下载中国省级边界 ...'
$chinaPath = Join-Path $publicGeo 'china.json'
Invoke-WebRequest -UseBasicParsing -Uri "$BoundBase/100000_full.json" -OutFile $chinaPath
$china = Get-Content -Raw -Encoding UTF8 $chinaPath | ConvertFrom-Json

$provinces = [ordered]@{}
$cities = [ordered]@{}
$aliases = [ordered]@{}

foreach ($feature in $china.features) {
    $properties = $feature.properties
    $name = [string]$properties.name
    if ([string]::IsNullOrWhiteSpace($name)) {
        continue
    }

    $provinceCenter = Read-Center $properties
    if ($null -ne $provinceCenter) {
        $provinces[$name] = $provinceCenter
        $provinceShort = Get-ProvinceShortName $name
        if ($provinceShort -and $provinceShort -ne $name) {
            $aliases[$provinceShort] = $name
        }
    }

    $adcode = [string]$properties.adcode
    if ([string]::IsNullOrWhiteSpace($adcode)) {
        continue
    }

    try {
        $children = Invoke-RestMethod -Uri "$BoundBase/${adcode}_full.json" -TimeoutSec 30
    }
    catch {
        Write-Warning "跳过 $name 的下级数据：$($_.Exception.Message)"
        continue
    }

    foreach ($child in $children.features) {
        $childProperties = $child.properties
        $childName = [string]$childProperties.name
        if ([string]::IsNullOrWhiteSpace($childName)) {
            continue
        }

        if ([string]$childProperties.level -ne 'city') {
            continue
        }

        if ($childName -match '直辖县级行政区划$') {
            continue
        }

        $cityCenter = Read-Center $childProperties
        if ($null -eq $cityCenter) {
            continue
        }

        $cities[$childName] = $cityCenter
        $cityShort = Get-CityShortName $childName
        if ($cityShort -and $cityShort -ne $childName) {
            $aliases[$cityShort] = $childName
        }
    }

    Start-Sleep -Milliseconds 80
}

$data = [ordered]@{
    source      = 'DataV GeoAtlas areas_v3 (https://geo.datav.aliyun.com/areas_v3/bound)'
    generatedAt = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
    provinces   = $provinces
    cities      = $cities
    aliases     = $aliases
}

$target = Join-Path $geoDir 'ChinaCityCoordinates.json'
$data | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 $target
Write-Host "写入 $target：$($provinces.Count) 个省级、$($cities.Count) 个市级、$($aliases.Count) 个别名。"

Write-Host '下载世界地图 ...'
Invoke-WebRequest -UseBasicParsing -Uri $WorldUrl -OutFile (Join-Path $publicGeo 'world.json')

$readme = @'
# 地图与地理数据

- `china.json`：中国省级行政区划边界，来自 [DataV GeoAtlas](https://geo.datav.aliyun.com/areas_v3/bound/100000_full.json)。
- `world.json`：世界国家边界，来自 [Natural Earth](https://www.naturalearthdata.com/) 110m admin-0（公有领域）。
- 省市中心点由 `tools/build-china-geo.ps1` 生成到后端嵌入资源，运行时不再下载。

DataV 边界用于本地演示与内部平台；上线前请按组织的数据合规要求确认边界数据的授权来源。
'@

Set-Content -Encoding UTF8 (Join-Path $publicGeo 'README.md') $readme
Write-Host '完成。'
