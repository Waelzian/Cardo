namespace Cardo.ServerControl.Contracts;

/// <summary>单次遥测上报的校验/接受结果，直接映射为 TelemetryAck。</summary>
public sealed record ServerTelemetryReportResult(
    string Status,
    ulong AcceptedThroughBatchSeq,
    ulong AcceptedThroughSampleSeq,
    ulong PolicyRevision,
    int RetryAfterMs,
    DateTimeOffset ServerTime)
{
    public static ServerTelemetryReportResult Rejected(string status, DateTimeOffset now)
        => new(status, 0, 0, 0, 0, now);
}
