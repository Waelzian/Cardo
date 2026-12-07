using System.Collections.Concurrent;
using System.Threading.Channels;
using Cardo.Agent.V1;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>代理握手后上报的会话信息。</summary>
public sealed record ServerAgentPeer(
    string AgentVersion,
    string Os,
    string Arch,
    IReadOnlyList<string> Capabilities);

/// <summary>代理连接的有界队列参数。</summary>
public sealed record AgentConnectionOptions(
    int OutboundCapacity,
    int StreamCapacity,
    TimeSpan StreamStallTimeout)
{
    public static AgentConnectionOptions Default { get; } = new(
        64,
        32,
        TimeSpan.FromSeconds(10));
}

/// <summary>
/// 单个在线代理的会话连接：有界出站队列、请求-响应关联表与流式订阅表。
/// 读写都在进程内完成，不落库。出站队列使用 <see cref="BoundedChannelFullMode.Wait"/>，
/// 代理变慢时由调用方的 <see cref="SendAsync"/> 自然形成背压。
/// </summary>
public sealed class AgentConnection(Guid serverId, AgentConnectionOptions options)
{
    private readonly Channel<ServerMessage> _outbound =
        Channel.CreateBounded<ServerMessage>(new BoundedChannelOptions(Math.Max(1, options.OutboundCapacity))
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        });

    private readonly ConcurrentDictionary<string, TaskCompletionSource<AgentMessage>> _pending =
        new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, AgentStream> _streams =
        new(StringComparer.Ordinal);

    public Guid ServerId { get; } = serverId;

    private ServerAgentPeer? _peer;
    private AgentBulkConnection? _bulk;
    private ulong _configVersion;
    private Action? _requestAbort;
    private readonly object _configGate = new();

    // 以下状态分别由读循环、会话收尾与后台任务跨线程读写，统一用 Volatile 保证可见性。
    public ServerAgentPeer? Peer
    {
        get => Volatile.Read(ref _peer);
        set => Volatile.Write(ref _peer, value);
    }

    /// <summary>与该控制连接配对的 bulk 数据通道；未建立时为 <c>null</c>。</summary>
    public AgentBulkConnection? Bulk
    {
        get => Volatile.Read(ref _bulk);
        set => Volatile.Write(ref _bulk, value);
    }

    /// <summary>最近一次下发给代理的配置版本；用于增量更新与避免回退。</summary>
    public ulong ConfigVersion
    {
        get => Volatile.Read(ref _configVersion);
        set => Volatile.Write(ref _configVersion, value);
    }

    /// <summary>关闭底层 gRPC 流的兜底回调；由 <c>Session</c> 设置。</summary>
    public Action? RequestAbort
    {
        get => Volatile.Read(ref _requestAbort);
        set => Volatile.Write(ref _requestAbort, value);
    }

    /// <summary>
    /// 生成严格递增的配置版本。以 UpdatedAt 毫秒为基准，但绝不小于“当前版本 + 1”，
    /// 避免同一毫秒内的多次修改被代理按“版本未增长”忽略。
    /// </summary>
    public ulong AdvanceConfigVersion(ulong candidate)
    {
        lock (_configGate)
        {
            _configVersion = Math.Max(candidate, _configVersion + 1);
            return _configVersion;
        }
    }

    public ChannelReader<ServerMessage> Outbound => _outbound.Reader;

    public async ValueTask SendAsync(ServerMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await _outbound.Writer.WriteAsync(message, cancellationToken);
        }
        catch (ChannelClosedException)
        {
            throw new BusinessErrorException(409, "agent_offline", "服务器代理连接已断开。");
        }
    }

    /// <summary>仅在收尾阶段使用：不等待、不抛错，避免取消路径上再次阻塞。</summary>
    public bool TrySend(ServerMessage message) => _outbound.Writer.TryWrite(message);

    public TaskCompletionSource<AgentMessage> RegisterPending(string key)
    {
        var source = new TaskCompletionSource<AgentMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        if (!_pending.TryAdd(key, source))
        {
            throw new BusinessErrorException(409, "agent_request_conflict", "同一请求已在进行中。");
        }

        return source;
    }

    public void RemovePending(string key) => _pending.TryRemove(key, out _);

    public bool CompletePending(string key, AgentMessage message)
        => _pending.TryRemove(key, out var source) && source.TrySetResult(message);

    public AgentStream RegisterStream(string key)
    {
        var stream = new AgentStream(options.StreamCapacity, options.StreamStallTimeout);

        if (!_streams.TryAdd(key, stream))
        {
            throw new BusinessErrorException(409, "agent_stream_conflict", "同一流式请求已在进行中。");
        }

        return stream;
    }

    public void RemoveStream(string key, AgentStream stream)
        => _streams.TryRemove(new KeyValuePair<string, AgentStream>(key, stream));

    public async ValueTask<bool> DeliverToStreamAsync(
        string key,
        AgentMessage message,
        CancellationToken cancellationToken)
        => _streams.TryGetValue(key, out var stream)
           && await stream.WriteAsync(message, cancellationToken);

    public void CompleteStream(string key)
    {
        if (_streams.TryRemove(key, out var stream))
        {
            stream.Complete();
        }
    }

    public void FailAll(Exception error)
    {
        _outbound.Writer.TryComplete();

        foreach (var entry in _pending)
        {
            entry.Value.TrySetException(error);
        }

        _pending.Clear();

        foreach (var entry in _streams)
        {
            entry.Value.Fail(error);
        }

        _streams.Clear();
    }
}
