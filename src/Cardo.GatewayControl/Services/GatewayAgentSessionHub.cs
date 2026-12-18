using System.Collections.Concurrent;
using System.Threading.Channels;
using Cardo.Agent.V1;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 进程内网关代理会话注册表：每个代理最多一条 gRPC Session 流。
/// 新连接替换旧连接；撤销/排空通过同一个连接下发 SessionTerminate。
/// </summary>
public sealed class GatewayAgentSessionHub
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, GatewaySessionConnection> _connections = new();

    public bool IsOnline(Guid agentId)
    {
        lock (_gate)
        {
            return _connections.ContainsKey(agentId);
        }
    }

    public bool TryGetConnection(Guid agentId, out GatewaySessionConnection? connection)
    {
        lock (_gate)
        {
            return _connections.TryGetValue(agentId, out connection);
        }
    }

    public GatewaySessionConnection Register(Guid agentId, string sessionId)
    {
        var connection = new GatewaySessionConnection(agentId, sessionId);
        GatewaySessionConnection? previous;

        lock (_gate)
        {
            _connections.TryGetValue(agentId, out previous);
            _connections[agentId] = connection;
        }

        if (previous is not null)
        {
            previous.MarkTerminating("replaced");
            previous.FailAllEphemeral("agent_replaced");
            previous.TryEnqueue(new ServerMessage
            {
                SessionTerminate = new SessionTerminate { Reason = "replaced" },
            });
            previous.CompleteOutbound();
            _ = AbortAfterTerminateAsync(previous);
        }

        return connection;
    }

    public void Unregister(GatewaySessionConnection connection)
    {
        lock (_gate)
        {
            if (_connections.TryGetValue(connection.AgentId, out var current)
                && ReferenceEquals(current, connection))
            {
                _connections.Remove(connection.AgentId);
            }
        }

        connection.FailAllEphemeral("agent_disconnected");
    }

    public bool TryEnqueue(Guid agentId, ServerMessage message)
    {
        GatewaySessionConnection? connection;

        lock (_gate)
        {
            _connections.TryGetValue(agentId, out connection);
        }

        return connection is not null && connection.TryEnqueue(message);
    }

    public bool TryCancel(Guid agentId, Guid commandId, string reason)
        => TryEnqueue(agentId, new ServerMessage
        {
            GatewayCommandCancel = new GatewayCommandCancel
            {
                CommandId = commandId.ToString(),
                Reason = reason,
            },
        });

    /// <summary>命令入队后唤醒在线会话，避免每个会话高频轮询数据库。</summary>
    public void NotifyAgents(IEnumerable<Guid> agentIds)
    {
        foreach (var agentId in agentIds.Distinct())
        {
            GatewaySessionConnection? connection;
            lock (_gate)
            {
                _connections.TryGetValue(agentId, out connection);
            }

            connection?.NotifyCommands();
        }
    }

    /// <summary>发送终止消息；closeStream=true 时在消息写完后中止连接。</summary>
    public async Task<bool> TerminateAsync(
        Guid agentId,
        string reason,
        bool closeStream,
        CancellationToken cancellationToken = default)
    {
        GatewaySessionConnection? connection;

        lock (_gate)
        {
            _connections.TryGetValue(agentId, out connection);
        }

        if (connection is null)
        {
            return false;
        }

        connection.MarkTerminating(reason);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            await connection.WriteAsync(new ServerMessage
            {
                SessionTerminate = new SessionTerminate { Reason = reason },
            }, timeout.Token);
            connection.CompleteOutbound();

            try
            {
                await connection.TerminateWritten.Task.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
            {
                // 写端可能已经断开；下面仍执行关闭兜底。
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ChannelClosedException)
        {
            // 连接已断开，不需要额外动作。
        }

        if (closeStream)
        {
            connection.Abort();
        }

        return true;
    }

    private static async Task AbortAfterTerminateAsync(GatewaySessionConnection connection)
    {
        try
        {
            await connection.TerminateWritten.Task.WaitAsync(TimeSpan.FromMilliseconds(500));
        }
        catch (TimeoutException)
        {
            // 旧连接可能已经卡住，直接中止。
        }

        connection.Abort();
    }
}

/// <summary>单个网关代理会话连接：有界出站队列、在途命令与终止信号。</summary>
public sealed class GatewaySessionConnection
{
    private readonly Channel<ServerMessage> _outbound =
        Channel.CreateBounded<ServerMessage>(new BoundedChannelOptions(128)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        });

    private readonly ConcurrentDictionary<Guid, string> _inFlight = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<GatewayCommandResult>> _ephemeral =
        new(StringComparer.Ordinal);
    private readonly Channel<bool> _commandSignal = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        SingleReader = true,
        SingleWriter = false,
        FullMode = BoundedChannelFullMode.DropWrite,
    });

    public GatewaySessionConnection(Guid agentId, string sessionId)
    {
        AgentId = agentId;
        SessionId = sessionId;
    }

    public Guid AgentId { get; }

    public string SessionId { get; }

    public ChannelReader<ServerMessage> Outbound => _outbound.Reader;

    public TaskCompletionSource TerminateWritten { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Action? RequestAbort { get; set; }

    private volatile bool _draining;
    private volatile bool _terminated;

    public bool IsDraining => _draining;

    public bool IsTerminated => _terminated;

    public void MarkDraining() => _draining = true;

    public void MarkTerminating(string reason)
    {
        _terminated = true;
        if (string.Equals(reason, "draining", StringComparison.OrdinalIgnoreCase))
        {
            _draining = true;
        }
    }

    public bool TryEnqueue(ServerMessage message) => _outbound.Writer.TryWrite(message);

    public void NotifyCommands() => _commandSignal.Writer.TryWrite(true);

    public async Task WaitForCommandsAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await _commandSignal.Reader.WaitToReadAsync(cancellationToken)
                .AsTask()
                .WaitAsync(timeout, cancellationToken);
            _commandSignal.Reader.TryRead(out _);
        }
        catch (TimeoutException)
        {
            // 兜底轮询时间到，继续尝试领取命令。
        }
    }

    public ValueTask WriteAsync(ServerMessage message, CancellationToken cancellationToken)
        => _outbound.Writer.WriteAsync(message, cancellationToken);

    public void CompleteOutbound() => _outbound.Writer.TryComplete();

    public void Abort() => RequestAbort?.Invoke();

    public IReadOnlyCollection<string> BusyKinds()
        => _inFlight.Values.ToHashSet(StringComparer.Ordinal);

    public bool TryAddInFlight(Guid commandId, string slotKind)
        => _inFlight.TryAdd(commandId, slotKind);

    public bool RemoveInFlight(Guid commandId)
        => _inFlight.TryRemove(commandId, out _);

    public IReadOnlyList<Guid> InFlightIds() => _inFlight.Keys.ToList();

    public bool TryRegisterEphemeral(string commandId, TaskCompletionSource<GatewayCommandResult> tcs)
        => !_terminated && _ephemeral.TryAdd(commandId, tcs);

    public bool TryCompleteEphemeral(GatewayCommandResult result)
        => !string.IsNullOrEmpty(result.CommandId)
           && _ephemeral.TryRemove(result.CommandId, out var tcs)
           && tcs.TrySetResult(result);

    public void RemoveEphemeral(string commandId)
        => _ephemeral.TryRemove(commandId, out _);

    public void FailAllEphemeral(string reason)
    {
        foreach (var entry in _ephemeral.ToArray())
        {
            if (_ephemeral.TryRemove(entry.Key, out var tcs))
            {
                tcs.TrySetException(new InvalidOperationException(reason));
            }
        }
    }
}
