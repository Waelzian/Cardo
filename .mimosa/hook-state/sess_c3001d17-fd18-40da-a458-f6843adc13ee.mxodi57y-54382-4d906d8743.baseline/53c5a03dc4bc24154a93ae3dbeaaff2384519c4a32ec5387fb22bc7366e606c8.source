using System.Collections.Concurrent;
using Cardo.Agent.V1;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 进程内在线代理注册表。每个服务器最多一个 <c>Session</c> 双向流；
/// 新连接顶掉旧连接，断线时所有挂起请求与流立即失败。
/// </summary>
public sealed class ServerAgentSessionHub(IOptions<ServerRecordingOptions> options)
{
    private readonly ConcurrentDictionary<Guid, AgentConnection> _connections = new();
    private readonly ConcurrentDictionary<Guid, AgentBulkConnection> _bulkConnections = new();

    private AgentConnectionOptions ConnectionOptions => new(
        options.Value.AgentOutboundCapacity,
        options.Value.AgentStreamCapacity,
        TimeSpan.FromSeconds(Math.Clamp(options.Value.AgentStreamStallSeconds, 1, 300)));

    public bool IsOnline(Guid serverId) => _connections.ContainsKey(serverId);

    /// <summary>在线代理的握手信息；离线或尚未 Hello 时返回 null。</summary>
    public ServerAgentPeer? GetPeer(Guid serverId)
        => _connections.TryGetValue(serverId, out var connection) ? connection.Peer : null;

    public AgentConnection Register(Guid serverId)
    {
        var connection = new AgentConnection(serverId, ConnectionOptions);

        if (_connections.TryRemove(serverId, out var previous))
        {
            previous.TrySend(new ServerMessage
            {
                SessionTerminate = new SessionTerminate { Reason = "replaced" },
            });

            previous.FailAll(new BusinessErrorException(
                409,
                "agent_replaced",
                "服务器代理已建立新连接，旧连接被替换。"));

            RemoveBulk(previous);
        }

        _connections[serverId] = connection;
        return connection;
    }

    public void Unregister(AgentConnection connection)
    {
        if (_connections.TryGetValue(connection.ServerId, out var current)
            && ReferenceEquals(current, connection))
        {
            _connections.TryRemove(connection.ServerId, out _);
            RemoveBulk(connection);
        }

        connection.FailAll(new BusinessErrorException(
            409,
            "agent_disconnected",
            "服务器代理连接已断开。"));
    }

    /// <summary>注册代理的 bulk 数据通道；控制连接必须仍在线。</summary>
    public AgentBulkConnection RegisterBulk(Guid serverId, AgentConnection control)
    {
        if (!_connections.TryGetValue(serverId, out var current) || !ReferenceEquals(current, control))
        {
            throw new BusinessErrorException(409, "agent_disconnected", "服务器代理控制连接已断开。");
        }

        var bulk = new AgentBulkConnection(serverId, options.Value.AgentOutboundCapacity)
        {
            Control = control,
        };

        if (_bulkConnections.TryRemove(serverId, out var previous))
        {
            previous.FailAll(new BusinessErrorException(
                409,
                "agent_replaced",
                "服务器代理已建立新的数据通道。"));
            previous.Abort();
        }

        _bulkConnections[serverId] = bulk;
        control.Bulk = bulk;

        // 注册期间控制连接可能刚好断开；断开路径读到的 Bulk 还是旧值，需要在此回收。
        if (!_connections.TryGetValue(serverId, out current) || !ReferenceEquals(current, control))
        {
            _bulkConnections.TryRemove(new KeyValuePair<Guid, AgentBulkConnection>(serverId, bulk));
            bulk.FailAll(new BusinessErrorException(409, "agent_disconnected", "服务器代理控制连接已断开。"));
            bulk.Abort();
            throw new BusinessErrorException(409, "agent_disconnected", "服务器代理控制连接已断开。");
        }

        return bulk;
    }

    public void UnregisterBulk(AgentBulkConnection bulk)
    {
        if (_bulkConnections.TryRemove(new KeyValuePair<Guid, AgentBulkConnection>(bulk.ServerId, bulk)))
        {
            bulk.FailAll(new BusinessErrorException(
                409,
                "agent_bulk_disconnected",
                "服务器代理数据通道已断开。"));
        }

        if (bulk.Control is { } control && ReferenceEquals(control.Bulk, bulk))
        {
            control.Bulk = null;
        }
    }

    public async Task<AgentBulkConnection> RequireBulkAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var control = Require(serverId);

        // 旧版代理未声明 bulk 能力时立即失败，避免每次请求都等满超时。
        if (control.Peer is { } peer
            && !peer.Capabilities.Contains("bulk", StringComparer.OrdinalIgnoreCase))
        {
            throw new BusinessErrorException(
                409,
                "agent_bulk_unavailable",
                "服务器代理版本过低，不支持数据通道。");
        }

        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (_bulkConnections.TryGetValue(serverId, out var bulk) && bulk.IsReady)
            {
                return bulk;
            }

            await Task.Delay(50, cancellationToken);
        }

        throw new BusinessErrorException(
            409,
            "agent_bulk_unavailable",
            "服务器代理数据通道未就绪。");
    }

    /// <summary>注册 bulk 流并下发控制流上的打开消息；打开失败时回收流。</summary>
    public async Task<BulkStream> OpenBulkStreamAsync(
        Guid serverId,
        string streamId,
        uint streamType,
        ServerMessage openMessage,
        CancellationToken cancellationToken)
    {
        var control = Require(serverId);
        var bulk = await RequireBulkAsync(serverId, cancellationToken);
        var stream = bulk.RegisterStream(streamId, streamType);

        try
        {
            await control.SendAsync(openMessage, cancellationToken);
            return stream;
        }
        catch
        {
            bulk.RemoveStream(streamId, stream);
            throw;
        }
    }

    private void RemoveBulk(AgentConnection control)
    {
        if (control.Bulk is { } bulk)
        {
            control.Bulk = null;

            if (_bulkConnections.TryRemove(
                    new KeyValuePair<Guid, AgentBulkConnection>(bulk.ServerId, bulk)))
            {
                bulk.FailAll(new BusinessErrorException(
                    409,
                    "agent_bulk_disconnected",
                    "服务器代理控制连接已断开。"));
                bulk.Abort();
            }
        }
    }

    /// <summary>关闭并回收一条 bulk 流。</summary>
    public void CloseStream(Guid serverId, string key, BulkStream stream)
    {
        if (_bulkConnections.TryGetValue(serverId, out var bulk))
        {
            bulk.RemoveStream(key, stream);
        }
    }

    /// <summary>
    /// 要求代理立即下线：发送终止消息、失败挂起请求并关闭连接。
    /// 代理未连接时返回 <c>false</c>，调用方无需额外处理。
    /// </summary>
    public async Task<bool> TerminateAsync(
        Guid serverId,
        string reason,
        CancellationToken cancellationToken)
    {
        if (!_connections.TryRemove(serverId, out var connection))
        {
            return false;
        }

        RemoveBulk(connection);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));

        try
        {
            await connection.SendAsync(
                new ServerMessage
                {
                    SessionTerminate = new SessionTerminate { Reason = reason },
                },
                timeout.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or BusinessErrorException)
        {
            // 队列已满或连接已关闭：仍然关闭连接；证书已吊销，代理无法重连。
        }

        connection.FailAll(new BusinessErrorException(409, "agent_terminated", reason));

        // 出站泵正常会在排空队列后取消读取；若写入阻塞，延时兜底强制取消。
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);
            try
            {
                connection.RequestAbort?.Invoke();
            }
            catch (ObjectDisposedException)
            {
                // 会话已自然结束并释放取消源。
            }
        }, CancellationToken.None);

        return true;
    }

    /// <summary>
    /// 立即断开在线会话但不发送 <c>SessionTerminate</c>，让代理按退避重连。
    /// 用于服务器停用：证书保留，重新启用后代理可自动恢复。
    /// </summary>
    public bool Disconnect(Guid serverId, string reason)
    {
        if (!_connections.TryRemove(serverId, out var connection))
        {
            return false;
        }

        RemoveBulk(connection);
        connection.FailAll(new BusinessErrorException(409, "agent_disconnected", reason));

        try
        {
            connection.RequestAbort?.Invoke();
        }
        catch (ObjectDisposedException)
        {
            // 会话已自然结束并释放取消源。
        }

        return true;
    }

    public AgentConnection Require(Guid serverId)
        => _connections.TryGetValue(serverId, out var connection)
            ? connection
            : throw new BusinessErrorException(409, "agent_offline", "服务器代理不在线。");

    /// <summary>在线时生成严格递增的配置版本；离线时直接返回候选值（重连后 Ack 会覆盖）。</summary>
    public ulong NextConfigVersion(Guid serverId, ulong candidate)
        => _connections.TryGetValue(serverId, out var connection)
            ? connection.AdvanceConfigVersion(candidate)
            : candidate;

    /// <summary>取消一个尚未完成的挂起请求；用于发送/建立流失败后的清理。</summary>
    public void RemovePending(Guid serverId, string key)
    {
        if (_connections.TryGetValue(serverId, out var connection))
        {
            connection.RemovePending(key);
        }
    }

    public Task SendAsync(Guid serverId, ServerMessage message, CancellationToken cancellationToken)
    {
        var connection = Require(serverId);
        return connection.SendAsync(message, cancellationToken).AsTask();
    }

    /// <summary>收尾路径专用：连接不存在或队列已满时返回 false，不阻塞。</summary>
    public bool TrySend(Guid serverId, ServerMessage message)
        => _connections.TryGetValue(serverId, out var connection) && connection.TrySend(message);

    /// <summary>发送单次请求并等待关联响应。</summary>
    public Task<AgentMessage> RequestAsync(
        Guid serverId,
        string key,
        ServerMessage message,
        CancellationToken cancellationToken)
        => RequestAsync(serverId, key, message, DefaultTimeout, cancellationToken);

    /// <summary>
    /// 发送单次请求并按调用方给出的超时等待响应。
    /// 文件操作等长流程必须使用与代理执行上限一致的超时，不能沿用默认 30 秒。
    /// </summary>
    public async Task<AgentMessage> RequestAsync(
        Guid serverId,
        string key,
        ServerMessage message,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var connection = Require(serverId);
        var pending = connection.RegisterPending(key);

        try
        {
            await connection.SendAsync(message, cancellationToken);
        }
        catch
        {
            connection.RemovePending(key);
            throw;
        }

        return await AwaitResponseAsync(connection, key, pending, timeout, cancellationToken);
    }

    private TimeSpan DefaultTimeout
        => TimeSpan.FromSeconds(Math.Clamp(options.Value.AgentRequestTimeoutSeconds, 1, 300));

    /// <summary>
    /// 先登记关联响应，再由调用方分多次发送；用于流式上传的最终确认。
    /// 超时由调用方指定：上传等长流程不能用默认的请求超时。
    /// </summary>
    public Task<AgentMessage> WaitForResponseAsync(
        Guid serverId,
        string key,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var connection = Require(serverId);
        var pending = connection.RegisterPending(key);
        return AwaitResponseAsync(connection, key, pending, timeout, cancellationToken);
    }

    private async Task<AgentMessage> AwaitResponseAsync(
        AgentConnection connection,
        string key,
        TaskCompletionSource<AgentMessage> pending,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            return await pending.Task.WaitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // 超时后通知代理终止长操作；代理按 request_id 取消并回 cancelled。
            connection.TrySend(new ServerMessage
            {
                CancelRequest = new CancelRequest { RequestId = key, Reason = "timeout" },
            });

            throw new BusinessErrorException(504, "agent_timeout", "等待服务器代理响应超时。");
        }
        finally
        {
            connection.RemovePending(key);
        }
    }

    /// <summary>注册流式订阅并发送打开请求；调用方负责在结束后移除订阅。</summary>
    public async Task<AgentStream> OpenStreamAsync(
        Guid serverId,
        string key,
        ServerMessage message,
        CancellationToken cancellationToken)
    {
        var connection = Require(serverId);
        var stream = connection.RegisterStream(key);

        try
        {
            await connection.SendAsync(message, cancellationToken);
        }
        catch (Exception ex)
        {
            connection.RemoveStream(key, stream);
            stream.Fail(ex);
        }

        return stream;
    }

    public void CloseStream(Guid serverId, string key, AgentStream stream)
    {
        if (_connections.TryGetValue(serverId, out var connection))
        {
            connection.RemoveStream(key, stream);
        }
    }
}
