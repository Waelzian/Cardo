namespace Cardo.Observability.RealtimeMap;

/// <summary>实时请求大屏的采集、GeoIP 与推送参数。</summary>
public sealed class RealtimeMapOptions
{
    public const string SectionName = "Observability:RealtimeMap";

    public bool Enabled { get; set; } = true;

    /// <summary>ClickHouse 实时流表；与 <c>Observability:LogStore</c> 共用连接与账号。</summary>
    public string Table { get; set; } = "gateway_access_stream";

    /// <summary>GeoIP 文件目录；相对路径按 ContentRoot 及其上级解析。</summary>
    public string DataDirectory { get; set; } = "deploy/geoip";

    public string GeoLite2CityFile { get; set; } = "GeoLite2-City.mmdb";

    public string Ip2RegionFile { get; set; } = "ip2region.xdb";

    /// <summary>绝对路径覆盖；为空时使用 DataDirectory + 文件名。</summary>
    public string? GeoLite2CityPath { get; set; }

    public string? Ip2RegionPath { get; set; }

    public int CacheSize { get; set; } = 50_000;

    public int CacheMinutes { get; set; } = 60;

    /// <summary>网关未配置坐标时的默认落点。</summary>
    public double DefaultLongitude { get; set; } = 121.4737;

    public double DefaultLatitude { get; set; } = 31.2304;

    public int TopArcs { get; set; } = 100;

    public int MaxSubscribers { get; set; } = 20;

    public int QueryTimeoutMs { get; set; } = 3000;

    /// <summary>网关坐标缓存时长；避免每秒查询 PostgreSQL。</summary>
    public int GatewayCacheSeconds { get; set; } = 30;
}
