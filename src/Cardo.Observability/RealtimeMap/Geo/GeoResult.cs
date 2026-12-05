namespace Cardo.Observability.RealtimeMap.Geo;

/// <summary>单个 IP 的地理结果；坐标为空表示无法落点。</summary>
public sealed record GeoResult(
    string Country,
    string CountryCode,
    string? Province,
    string? City,
    string? Isp,
    double? Longitude,
    double? Latitude,
    string Label,
    string Source,
    bool IsPrivate)
{
    public static GeoResult Unknown(string source = "unknown")
        => new(string.Empty, string.Empty, null, null, null, null, null, "未知地区", source, false);

    public static GeoResult Private(double longitude, double latitude)
        => new("内网", "PRIVATE", null, null, null, longitude, latitude, "内网/局域网", "private", true);
}

/// <summary>GeoIP 数据文件与运行状态；页面用它决定是否显示警告。</summary>
public sealed record GeoIpStatus(
    bool Available,
    bool GeoLite2Loaded,
    bool Ip2RegionLoaded,
    string? GeoLite2Path,
    string? Ip2RegionPath,
    string? Error,
    DateTimeOffset? LoadedAt,
    int CacheEntries,
    string? Provider);
