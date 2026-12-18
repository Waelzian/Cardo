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
public sealed partial class ServerAgentSessionHub(
    IOptions<ServerRecordingOptions> options,
    IOptions<ServerOptions> serverOptions)
{
    private readonly ConcurrentDictionary<Guid, AgentConnection> _connections = new();
    private readonly ConcurrentDictionary<Guid, AgentBulkConnection> _bulkConnections = new();
    private readonly TimeSpan _heartbeatTimeout = TimeSpan.FromSeconds(
        Math.Clamp(serverOptions.Value.OfflineAfterSeconds, 5, 3600));

    private AgentConnectionOptions ConnectionOptions => new(
        options.Value.AgentOutboundCapacity,
        options.Value.AgentStreamCapacity,
        TimeSpan.FromSeconds(Math.Clamp(options.Value.AgentStreamStallSeconds, 1, 300)));

    public bool IsOnline(Guid serverId)
        => _connections.TryGetValue(serverId, out var connection)
           && connection.IsHeartbeatFresh(_heartbeatTimeout);

    /// <summary>在线代理的握手信息；离线或尚未 Hello 时返回 null。</summary>
    public ServerAgentPeer? GetPeer(Guid serverId)
        => IsOnline(serverId) && _connections.TryGetValue(serverId, out var connection)
            ? connection.Peer
            : null;

    /// <summary>创建一份待握手连接；Hello 校验通过并发送 Ack 后才通过 Promote 上线。</summary>
    public AgentConnection Register(Guid serverId)
        => new(serverId, ConnectionOptions);

    /// <summary>新连接握手完成：替换旧连接并立即通知/中止旧流。</summary>
    public void Promote(AgentConnection connection)
    {
        if (_connections.TryGetValue(connection.ServerId, out var previous)
            && !ReferenceEquals(previous, connection))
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
            // 给旧会话的出站泵留出排空 SessionTerminate 的时间，再强制取消底层流。
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);
                AbortSafely(previous);
            }, CancellationToken.None);
        }

        _connections[connection.ServerId] = connection;
    }

    public void Unregister(AgentConnection connection)
    {
        if (_connections.TryRemove(
                new KeyValuePair<Guid, AgentConnection>(connection.ServerId, connection)))
        {
            RemoveBulk(connection);
        }

        connection.FailAll(new BusinessErrorException(
            409,
            "agent_disconnected",
            "服务器代理连接已断开。"));
    }

    private static void AbortSafely(AgentConnection connection)
    {
        try
        {
            connection.RequestAbort?.Invoke();
        }
        catch (ObjectDisposedException)
        {
            // 会话已自然结束并释放取消源。
        }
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

    public AgentConnection Require(Guid serverId)
        => _connections.TryGetValue(serverId, out var connection) && connection.IsEstablished
            ? connection.IsHeartbeatFresh(_heartbeatTimeout)
                ? connection
                : throw new BusinessErrorException(409, "agent_offline", "服务器代理心跳超时，当前不在线。")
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

    /// <summary>
    /// 下发会话配置并登记待确认消息；离线返回 false，发送失败时保留待重发消息由心跳重试。
    /// </summary>
    public async Task<bool> SendSessionConfigAsync(
        Guid serverId,
        SessionConfigUpdate update,
        CancellationToken cancellationToken)
    {
        try
        {
            var connection = Require(serverId);
            var message = new ServerMessage { SessionConfigUpdate = update };
            connection.PendingConfig = message;

            // 队列满时最多等待 2 秒，避免更新请求被单个慢代理拖死；待确认消息仍由心跳补发。
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            await connection.SendAsync(message, timeout.Token);
            return true;
        }
        catch (Exception)
        {
            // 离线时由重连 Ack 下发最新配置；已登记连接发送失败则交由心跳补发。
            return false;
        }
    }

    /// <summary>收尾路径专用：连接不存在、离线或队列已满时返回 false，不阻塞。</summary>
    public bool TrySend(Guid serverId, ServerMessage message)
        => IsOnline(serverId)
           && _connections.TryGetValue(serverId, out var connection)
           && connection.TrySend(message);

}
