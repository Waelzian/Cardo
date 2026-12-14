using System.Collections.Concurrent;
using System.Threading.Channels;
using Cardo.Agent.V1;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 单个在线代理的 bulk 数据通道。与控制流平行存在：
/// 控制流负责打开/关闭与元数据，本通道只承载字节与信用。
/// </summary>
public sealed class AgentBulkConnection(Guid serverId, int outboundCapacity)
{
    private const int DownloadLimit = 2;
    private const int UploadLimit = 2;
    private const int TerminalLimit = 8;
    private const int LogLimit = 2;

    private readonly Channel<BulkFrame> _outbound = Channel.CreateBounded<BulkFrame>(
        new BoundedChannelOptions(Math.Max(8, outboundCapacity))
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        });

    private readonly ConcurrentDictionary<string, BulkStream> _streams = new(StringComparer.Ordinal);

    private readonly SemaphoreSlim _downloads = new(DownloadLimit);
    private readonly SemaphoreSlim _uploads = new(UploadLimit);
    private readonly SemaphoreSlim _terminals = new(TerminalLimit);
    private readonly SemaphoreSlim _logs = new(LogLimit);

    public Guid ServerId { get; } = serverId;

    /// <summary>由对应的控制连接设置；控制连接断开时一并失败本通道。</summary>
    public AgentConnection? Control { get; init; }

    public bool IsReady { get; private set; }

    /// <summary>关闭底层 gRPC 流的兜底回调；由 <c>BulkSession</c> 设置。</summary>
    public Action? RequestAbort { get; set; }

    public ChannelReader<BulkFrame> Outbound => _outbound.Reader;

    public BulkStream RegisterStream(string streamId, uint streamType)
    {
        var semaphore = streamType switch
        {
            BulkStreamTypes.Download => _downloads,
            BulkStreamTypes.Upload => _uploads,
            BulkStreamTypes.Terminal => _terminals,
            BulkStreamTypes.ContainerLogs => _logs,
            BulkStreamTypes.LogFollow => _logs,
            _ => throw new BusinessErrorException(400, "invalid_stream_type", "未知的数据流类型。"),
        };

        if (!semaphore.Wait(0))
        {
            throw new BusinessErrorException(
                429,
                "quota_exceeded",
                streamType switch
                {
                    BulkStreamTypes.Download => "并发下载已达到上限。",
                    BulkStreamTypes.Upload => "并发上传已达到上限。",
                    BulkStreamTypes.Terminal => "并发终端已达到上限。",
                    _ => "并发日志读取已达到上限。",
                });
        }

        var stream = new BulkStream(
            streamId,
            streamType,
            SendFrameAsync,
            () => semaphore.Release());

        if (!_streams.TryAdd(streamId, stream))
        {
            semaphore.Release();
            throw new BusinessErrorException(409, "agent_stream_conflict", "同一数据流已在进行中。");
        }

        return stream;
    }

    public void RemoveStream(string streamId)
    {
        if (_streams.TryRemove(streamId, out var stream))
        {
            stream.Close();
        }
    }

    public void RemoveStream(string streamId, BulkStream stream)
    {
        if (_streams.TryRemove(new KeyValuePair<string, BulkStream>(streamId, stream)))
        {
            stream.Close();
        }
    }

    public async ValueTask SendFrameAsync(BulkFrame frame, CancellationToken cancellationToken)
    {
        try
        {
            await _outbound.Writer.WriteAsync(frame, cancellationToken);
        }
        catch (ChannelClosedException)
        {
            throw new BusinessErrorException(409, "agent_bulk_unavailable", "服务器代理数据通道已断开。");
        }
    }

    public ValueTask DispatchAsync(BulkFrame frame, CancellationToken cancellationToken)
    {
        switch (frame.Kind)
        {
            case BulkFrame.Types.Kind.Hello:
                IsReady = true;
                break;

            case BulkFrame.Types.Kind.Credit:
                if (_streams.TryGetValue(frame.StreamId, out var credited))
                {
                    if (credited.StreamType != frame.StreamType)
                    {
                        FailProtocol(frame.StreamId, "信用帧的数据流类型与注册类型不一致。");
                        break;
                    }

                    credited.Grant((long)frame.CreditBytes);
                }

                break;

            case BulkFrame.Types.Kind.Data:
                if (_streams.TryGetValue(frame.StreamId, out var receiving))
                {
                    if (receiving.StreamType != frame.StreamType)
                    {
                        FailProtocol(frame.StreamId, "数据帧的数据流类型与注册类型不一致。");
                        break;
                    }

                    if (!receiving.AcceptInboundSequence(frame.Seq))
                    {
                        FailProtocol(frame.StreamId, "代理数据帧序号不连续。");
                        break;
                    }

                    receiving.DeliverData(frame.Payload.Memory, frame.TotalBytes);
                }

                break;

            case BulkFrame.Types.Kind.End:
                if (_streams.TryGetValue(frame.StreamId, out var ending))
                {
                    if (ending.StreamType != frame.StreamType)
                    {
                        FailProtocol(frame.StreamId, "结束帧的数据流类型与注册类型不一致。");
                        break;
                    }

                    ending.DeliverEnd(frame.Sha256, frame.TotalBytes);
                    RemoveStream(frame.StreamId);
                }

                break;

            case BulkFrame.Types.Kind.Error:
                if (_streams.TryGetValue(frame.StreamId, out var failed))
                {
                    if (failed.StreamType != frame.StreamType)
                    {
                        FailProtocol(frame.StreamId, "错误帧的数据流类型与注册类型不一致。");
                        break;
                    }

                    failed.DeliverError(frame.ErrorCode, frame.ErrorMessage);
                    RemoveStream(frame.StreamId);
                }

                break;
        }

        return ValueTask.CompletedTask;
    }

    private void FailProtocol(string streamId, string message)
    {
        if (_streams.TryGetValue(streamId, out var stream))
        {
            stream.DeliverError("agent_protocol_error", message);
            RemoveStream(streamId);
        }
    }

    /// <summary>投递控制流上与某条 bulk 流关联的消息（如终端关闭）。</summary>
    public bool DeliverControl(string streamId, AgentMessage message)
        => _streams.TryGetValue(streamId, out var stream) && stream.DeliverControl(message);

    /// <summary>用控制流上的结构化错误立即终止对应的 bulk 流，避免调用方等到空闲超时。</summary>
    public bool FailStream(string streamId, string code, string message)
    {
        if (!_streams.TryGetValue(streamId, out var stream))
        {
            return false;
        }

        stream.DeliverError(code, message);
        RemoveStream(streamId);
        return true;
    }

    public void FailAll(Exception error)
    {
        _outbound.Writer.TryComplete();

        foreach (var entry in _streams)
        {
            entry.Value.Fail(error);
        }

        _streams.Clear();
    }

    public void Abort() => RequestAbort?.Invoke();
}
