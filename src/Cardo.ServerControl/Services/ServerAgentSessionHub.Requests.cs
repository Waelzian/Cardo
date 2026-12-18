using Cardo.Agent.V1;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerAgentSessionHub
{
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 调用方取消时也通知代理终止操作，避免代理继续执行无人等待的请求。
            connection.TrySend(new ServerMessage
            {
                CancelRequest = new CancelRequest { RequestId = key, Reason = "cancelled" },
            });

            throw;
        }
        catch (OperationCanceledException)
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
