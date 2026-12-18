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
/// 单个代理会话连接：有界出站队列、请求-响应关联表、流式订阅表与握手/心跳状态。
/// 只有在 Hello 校验通过后才视为已建立会话；在线判定由心跳新鲜度派生。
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
    private ulong _appliedConfigVersion;
    private Action? _requestAbort;
    private ServerMessage? _pendingConfig;
    private readonly object _configGate = new();
    private readonly object _heartbeatGate = new();
    private long _establishedTicks;
    private long _lastHeartbeatTicks;
    private long _terminationRequested;
    private string _sessionId = string.Empty;
    private string _agentInstanceId = string.Empty;
    private int _protocolVersion;
    private int _heartbeatIntervalMs = 10_000;
    private ulong _lastHeartbeatSeq;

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

    /// <summary>最近一次未确认的会话配置消息；心跳发现版本落后时重发。</summary>
    public ServerMessage? PendingConfig
    {
        get => Volatile.Read(ref _pendingConfig);
        set => Volatile.Write(ref _pendingConfig, value);
    }

    /// <summary>最近一次下发给代理的期望配置版本。</summary>
    public ulong ConfigVersion
    {
        get => Volatile.Read(ref _configVersion);
        set => Volatile.Write(ref _configVersion, value);
    }

    public ulong AppliedConfigVersion => Volatile.Read(ref _appliedConfigVersion);

    public bool IsEstablished => Volatile.Read(ref _establishedTicks) != 0;

    public bool IsTerminationRequested => Volatile.Read(ref _terminationRequested) != 0;

    public string SessionId => _sessionId;

    public string AgentInstanceId => _agentInstanceId;

    public int ProtocolVersion => Volatile.Read(ref _protocolVersion);

    public int HeartbeatIntervalMs => Volatile.Read(ref _heartbeatIntervalMs);

    public Action? RequestAbort
    {
        get => Volatile.Read(ref _requestAbort);
        set => Volatile.Write(ref _requestAbort, value);
    }

    /// <summary>Hello 校验通过后调用；此前连接不对外视为在线。</summary>
    public void Establish(string sessionId, int protocolVersion, int heartbeatIntervalMs, string agentInstanceId)
    {
        _sessionId = sessionId;
        _agentInstanceId = agentInstanceId;
        Volatile.Write(ref _protocolVersion, protocolVersion);
        Volatile.Write(ref _heartbeatIntervalMs, Math.Clamp(heartbeatIntervalMs, 1_000, 300_000));
        var now = DateTime.UtcNow.Ticks;
        Volatile.Write(ref _lastHeartbeatTicks, now);
        Volatile.Write(ref _establishedTicks, now);
    }

    /// <summary>记录一次应用层心跳；重复/回退序号不刷新心跳时间。</summary>
    public bool TouchHeartbeat(ulong seq, out bool advanced)
    {
        lock (_heartbeatGate)
        {
            if (seq != 0 && seq <= _lastHeartbeatSeq)
            {
                advanced = false;
                return false;
            }

            _lastHeartbeatSeq = seq;
            advanced = true;
            Volatile.Write(ref _lastHeartbeatTicks, DateTime.UtcNow.Ticks);
            return true;
        }
    }

    public void MarkAppliedConfig(ulong version)
    {
        lock (_configGate)
        {
            if (version > _appliedConfigVersion)
            {
                _appliedConfigVersion = version;
            }
        }
    }

    /// <summary>协议 v4 代理必须持续发送心跳；v3 旧代理按已建立会话兼容。</summary>
    public bool IsHeartbeatFresh(TimeSpan timeout)
    {
        if (!IsEstablished)
        {
            return false;
        }

        if (ProtocolVersion < 4)
        {
            return true;
        }

        var last = Volatile.Read(ref _lastHeartbeatTicks);
        return DateTime.UtcNow.Ticks - last <= timeout.Ticks;
    }

    public void MarkTerminationRequested() => Interlocked.Exchange(ref _terminationRequested, 1);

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
        Volatile.Write(ref _establishedTicks, 0);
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
