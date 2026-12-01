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

    public bool IsOnline(Guid serverId) => _connections.ContainsKey(serverId);

    public AgentConnection Register(Guid serverId)
    {
        var connection = new AgentConnection(serverId);

        if (_connections.TryRemove(serverId, out var previous))
        {
            previous.FailAll(new BusinessErrorException(
                409,
                "agent_replaced",
                "服务器代理已建立新连接，旧连接被替换。"));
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
        }

        connection.FailAll(new BusinessErrorException(
            409,
            "agent_disconnected",
            "服务器代理连接已断开。"));
    }

    public AgentConnection Require(Guid serverId)
        => _connections.TryGetValue(serverId, out var connection)
            ? connection
            : throw new BusinessErrorException(409, "agent_offline", "服务器代理不在线。");

    public bool Send(Guid serverId, ServerMessage message)
        => _connections.TryGetValue(serverId, out var connection) && connection.Send(message);

    /// <summary>发送单次请求并等待关联响应。</summary>
    public async Task<AgentMessage> RequestAsync(
        Guid serverId,
        string key,
        ServerMessage message,
        CancellationToken cancellationToken)
    {
        var connection = Require(serverId);
        var pending = connection.RegisterPending(key);

        if (!connection.Send(message))
        {
            connection.RemovePending(key);
            throw new BusinessErrorException(409, "agent_offline", "服务器代理连接不可写。");
        }

        return await AwaitResponseAsync(connection, key, pending, cancellationToken);
    }

    /// <summary>
    /// 先登记关联响应，再由调用方分多次发送；用于流式上传的最终确认。
    /// 方法同步登记后立即返回等待任务，调用方可以安全地随后发送数据。
    /// </summary>
    public Task<AgentMessage> WaitForResponseAsync(
        Guid serverId,
        string key,
        CancellationToken cancellationToken)
    {
        var connection = Require(serverId);
        var pending = connection.RegisterPending(key);
        return AwaitResponseAsync(connection, key, pending, cancellationToken);
    }

    private async Task<AgentMessage> AwaitResponseAsync(
        AgentConnection connection,
        string key,
        TaskCompletionSource<AgentMessage> pending,
        CancellationToken cancellationToken)
    {
        var timeout = TimeSpan.FromSeconds(Math.Clamp(options.Value.AgentRequestTimeoutSeconds, 1, 300));

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            return await pending.Task.WaitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(504, "agent_timeout", "等待服务器代理响应超时。");
        }
        finally
        {
            connection.RemovePending(key);
        }
    }

    /// <summary>注册流式订阅并发送打开请求；调用方负责在结束后移除订阅。</summary>
    public AgentStream OpenStream(Guid serverId, string key, ServerMessage message)
    {
        var connection = Require(serverId);
        var stream = connection.RegisterStream(key);

        if (!connection.Send(message))
        {
            connection.RemoveStream(key, stream);
            stream.Fail(new BusinessErrorException(409, "agent_offline", "服务器代理连接不可写。"));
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
