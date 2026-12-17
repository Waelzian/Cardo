using System.Threading.Channels;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Stores;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>服务端对一批遥测样本的持久化结果；失败时 Agent 必须保留样本重试。</summary>
public sealed record ServerTelemetryBatchResult(bool Success, string? Error);

public sealed class ServerTelemetrySampleBatch(
    Guid serverId,
    IReadOnlyList<ServerMetricReport> samples,
    TaskCompletionSource<ServerTelemetryBatchResult>? completion = null)
{
    public Guid ServerId { get; } = serverId;

    public IReadOnlyList<ServerMetricReport> Samples { get; } = samples;

    public TaskCompletionSource<ServerTelemetryBatchResult> Completion { get; } =
        completion ?? new TaskCompletionSource<ServerTelemetryBatchResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>
/// 15s 样本的写入队列。满时等待而不是丢弃，让 gRPC 上报形成背压；
/// 1s 实时样本不进入本队列，仍只写被查看节点的内存窗口。
/// </summary>
public sealed class ServerTelemetryIngestQueue
{
    private readonly Channel<ServerTelemetrySampleBatch> _channel;

    public ServerTelemetryIngestQueue(IOptions<ServerTelemetryOptions> options)
    {
        var capacity = Math.Clamp(options.Value.Ingest.QueueCapacity, 256, 500_000);

        _channel = Channel.CreateBounded<ServerTelemetrySampleBatch>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        });
    }

    public ChannelReader<ServerTelemetrySampleBatch> Reader => _channel.Reader;

    public int Depth => Reader.CanCount ? Reader.Count : 0;

    public ValueTask EnqueueAsync(ServerTelemetrySampleBatch batch, CancellationToken cancellationToken)
        => _channel.Writer.WriteAsync(batch, cancellationToken);
}
