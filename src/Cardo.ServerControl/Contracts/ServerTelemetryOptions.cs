namespace Cardo.ServerControl.Contracts;

/// <summary>遥测存储模式；字符串与配置直接对应，避免配置值大小写漂移。</summary>
public static class ServerTelemetryStoreModes
{
    public const string Postgres = "postgres";
    public const string Dual = "dual";
    public const string ClickHouse = "clickhouse";
    public const string Observer = "observer";

    public static string Normalize(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant();

        return normalized switch
        {
            Dual => Dual,
            ClickHouse => ClickHouse,
            Observer => Observer,
            _ => Postgres,
        };
    }
}

/// <summary>服务器遥测的存储、摄取与容量策略，绑定 <c>Server:Telemetry</c>。</summary>
public sealed class ServerTelemetryOptions
{
    public const string SectionName = "Server:Telemetry";

    /// <summary>写入模式：postgres / dual / clickhouse / observer。</summary>
    public string Store { get; set; } = ServerTelemetryStoreModes.Postgres;

    /// <summary>读取模式：postgres / clickhouse / observer；与写入模式解耦，支持切读后回滚。</summary>
    public string ReadStore { get; set; } = ServerTelemetryStoreModes.Postgres;

    public ServerTelemetryClickHouseOptions ClickHouse { get; set; } = new();

    public ServerTelemetryObserverOptions Observer { get; set; } = new();

    public ServerTelemetryIngestOptions Ingest { get; set; } = new();

    public ServerTelemetryStorageOptions Storage { get; set; } = new();

    /// <summary>默认采集/上报周期（毫秒）：所有节点低频采集，详情页查看时再下发查看租约。</summary>
    public int DefaultSampleIntervalMs { get; set; } = 15_000;

    public int DefaultReportIntervalMs { get; set; } = 15_000;

    /// <summary>查看租约下的高分辨率采集/上报周期。</summary>
    public int WatchSampleIntervalMs { get; set; } = 1_000;

    public int WatchReportIntervalMs { get; set; } = 2_000;

    /// <summary>查看租约有效期（秒）；前端轮询实时接口续约。</summary>
    public int WatchLeaseSeconds { get; set; } = 45;

    /// <summary>单批允许的最大样本数与硬上限；超过硬上限直接拒绝。</summary>
    public int MaxBatchSamples { get; set; } = 120;

    public int HardMaxBatchSamples { get; set; } = 240;

    /// <summary>样本时间戳允许的未来偏差与过去跨度（秒）。</summary>
    public int MaxFutureSkewSeconds { get; set; } = 120;

    public int MaxPastSampleSeconds { get; set; } = 900;

    public string StoreMode => ServerTelemetryStoreModes.Normalize(Store);

    public bool WritesPostgresSamples => StoreMode is ServerTelemetryStoreModes.Postgres or ServerTelemetryStoreModes.Dual;

    public bool WritesClickHouse => StoreMode is ServerTelemetryStoreModes.ClickHouse or ServerTelemetryStoreModes.Dual;

    public bool WritesObserver => StoreMode == ServerTelemetryStoreModes.Observer;

    public bool ReadsClickHouse => ServerTelemetryStoreModes.Normalize(ReadStore) == ServerTelemetryStoreModes.ClickHouse;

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

public sealed class ServerTelemetryClickHouseOptions
{
    public bool Enabled { get; set; } = true;

    public string Url { get; set; } = "http://127.0.0.1:18123";

    public string Database { get; set; } = "cardo";

    public string Username { get; set; } = "cardo";

    public string Password { get; set; } = string.Empty;

    /// <summary>容量守卫的 DDL 账号；为空时回退到读写账号（仅建议本机开发使用）。</summary>
    public string DdlUsername { get; set; } = string.Empty;

    public string DdlPassword { get; set; } = string.Empty;

    public int QueryTimeoutMs { get; set; } = 5000;

    public int InsertTimeoutMs { get; set; } = 30000;

    public long MaxQueryMemoryBytes { get; set; } = 256L * 1024 * 1024;
}

public sealed class ServerTelemetryIngestOptions
{
    /// <summary>样本批次队列容量；满时对代理形成背压。</summary>
    public int QueueCapacity { get; set; } = 20_000;

    public int FlushIntervalMs { get; set; } = 1000;

    public int MaxBatchesPerFlush { get; set; } = 5_000;

    public int MaxRowsPerInsert { get; set; } = 10_000;
}

public sealed class ServerTelemetryStorageOptions
{
    /// <summary>是否启用容量守卫；关闭后仅依赖 ClickHouse TTL。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>两张遥测表的磁盘上限（压缩后字节）；默认 80 GiB。</summary>
    public long MaxBytes { get; set; } = 80L * 1024 * 1024 * 1024;

    /// <summary>容量守卫允许删除到的 raw 最小保留天数。</summary>
    public int MinRawDays { get; set; } = 2;

    /// <summary>容量守卫允许删除到的 rollup 最小保留天数。</summary>
    public int MinRollupDays { get; set; } = 14;

    public int GuardIntervalMinutes { get; set; } = 10;

    public int WarningPercent { get; set; } = 80;

    /// <summary>清理目标水位；降到该比例以下才停止。</summary>
    public int TargetPercent { get; set; } = 90;
}
