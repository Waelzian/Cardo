namespace Cardo.ServerControl.Contracts;

/// <summary>遥测存储模式；字符串与配置直接对应，避免配置值大小写漂移。</summary>
public static class ServerTelemetryStoreModes
{
    public const string Postgres = "postgres";
    public const string Observer = "observer";

    public static string Normalize(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant();

        return normalized == Postgres ? Postgres : Observer;
    }
}

/// <summary>服务器遥测的存储、摄取与容量策略，绑定 <c>Server:Telemetry</c>。</summary>
public sealed class ServerTelemetryOptions
{
    public const string SectionName = "Server:Telemetry";

    /// <summary>写入模式：observer（VictoriaMetrics，默认）或 postgres（内置表）。</summary>
    public string Store { get; set; } = ServerTelemetryStoreModes.Observer;

    /// <summary>读取模式：observer（默认）或 postgres。</summary>
    public string ReadStore { get; set; } = ServerTelemetryStoreModes.Observer;

    public ServerTelemetryObserverOptions Observer { get; set; } = new();

    public ServerTelemetryIngestOptions Ingest { get; set; } = new();

    /// <summary>默认采集/上报周期（毫秒）：所有节点低频采集，详情页查看时再下发查看租约。</summary>
    public int DefaultSampleIntervalMs { get; set; } = 15_000;

    public int DefaultReportIntervalMs { get; set; } = 15_000;

    /// <summary>查看租约下的高分辨率采集/上报周期。</summary>
    public int WatchSampleIntervalMs { get; set; } = 1_000;

    public int WatchReportIntervalMs { get; set; } = 1_000;

    /// <summary>查看租约有效期（秒）；前端轮询实时接口续约。</summary>
    public int WatchLeaseSeconds { get; set; } = 45;

    /// <summary>单批允许的最大样本数与硬上限；超过硬上限直接拒绝。</summary>
    public int MaxBatchSamples { get; set; } = 120;

    public int HardMaxBatchSamples { get; set; } = 240;

    /// <summary>样本时间戳允许的未来偏差与过去跨度（秒）。</summary>
    public int MaxFutureSkewSeconds { get; set; } = 120;

    public int MaxPastSampleSeconds { get; set; } = 900;

    public string StoreMode => ServerTelemetryStoreModes.Normalize(Store);

    public bool WritesPostgresSamples => StoreMode == ServerTelemetryStoreModes.Postgres;

    public bool WritesObserver => StoreMode == ServerTelemetryStoreModes.Observer;

    public bool ReadsObserver => ServerTelemetryStoreModes.Normalize(ReadStore) == ServerTelemetryStoreModes.Observer;
}

public sealed class ServerTelemetryObserverOptions
{
    public bool Enabled { get; set; } = true;

    public string Url { get; set; } = "http://127.0.0.1:4318";

    public string IngestToken { get; set; } = string.Empty;

    public string QueryToken { get; set; } = string.Empty;

    public int QueryTimeoutMs { get; set; } = 5000;

    public int InsertTimeoutMs { get; set; } = 15000;
}

public sealed class ServerTelemetryIngestOptions
{
    /// <summary>样本批次队列容量；满时对代理形成背压。</summary>
    public int QueueCapacity { get; set; } = 20_000;

    public int FlushIntervalMs { get; set; } = 1000;

    public int MaxBatchesPerFlush { get; set; } = 5_000;

    public int MaxRowsPerInsert { get; set; } = 10_000;
}
