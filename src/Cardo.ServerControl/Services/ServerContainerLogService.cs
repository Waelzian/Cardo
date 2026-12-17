using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>容器尾部日志：从代理流式读取并聚合成有上限的文本。</summary>
public sealed class ServerContainerLogService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    IOptions<ServerRecordingOptions> options,
    AuditEventWriter audit)
{
    private const int MaxTotalBytes = 1024 * 1024;

    public async Task<ServerContainerLogsResponse> ReadAsync(
        Guid serverId,
        string containerId,
        int? tail,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var serverStatus = await db.Servers
            .Where(x => x.Id == serverId && x.DeletedAt == null)
            .Select(x => x.Status)
            .FirstOrDefaultAsync(cancellationToken);

        if (serverStatus is null)
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        if (serverStatus != Cardo.Data.Entities.ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止读取容器日志。");
        }

        var id = (containerId ?? string.Empty).Trim();
        if (id.Length is 0 or > 255)
        {
            throw BusinessErrorException.InvalidField(
                "container_id_invalid",
                "containerId",
                "容器 ID 必须为 1 到 255 个字符。");
        }

        var lines = Math.Clamp(tail ?? 200, 1, 5000);
        var requestId = Guid.NewGuid().ToString("N");

        var stream = await hub.OpenBulkStreamAsync(
            serverId,
            requestId,
            BulkStreamTypes.ContainerLogs,
            new ServerMessage
            {
                FetchContainerLogs = new FetchContainerLogs
                {
                    RequestId = requestId,
                    ContainerId = id,
                    TailLines = lines,
                },
            },
            cancellationToken);

        using var buffer = new MemoryStream();
        long total = 0;
        var completed = false;
        var truncated = false;
        var abortReason = "user_cancelled";

        var idleTimeout = TimeSpan.FromSeconds(
            Math.Clamp(options.Value.StreamIdleTimeoutSeconds, 5, 600));
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idle.CancelAfter(idleTimeout);

        try
        {
            await foreach (var chunk in stream.ReadAsync(idle.Token))
            {
                idle.CancelAfter(idleTimeout);

                if (chunk.Kind == BulkEventKind.Error)
                {
                    completed = true;
                    if (string.Equals(chunk.ErrorCode, "truncated", StringComparison.Ordinal))
                    {
                        truncated = true;
                        break;
                    }

                    throw BulkErrorMapper.ToException(chunk.ErrorCode, chunk.ErrorMessage);
                }

                if (chunk.Kind == BulkEventKind.Data && chunk.Data.Length > 0)
                {
                    var take = (int)Math.Min(chunk.Data.Length, MaxTotalBytes - total);

                    if (take > 0)
                    {
                        buffer.Write(chunk.Data.Span[..take]);
                        total += take;
                    }
                }

                if (chunk.Kind == BulkEventKind.End)
                {
                    completed = true;
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            abortReason = "timeout";
            throw new BusinessErrorException(504, "agent_timeout", "等待代理日志数据超时。");
        }
        finally
        {
            // 客户端断开或空闲超时：通知代理停止采集并释放日志槽位。
            if (!completed)
            {
                hub.TrySend(serverId, new ServerMessage
                {
                    CancelRequest = new CancelRequest
                    {
                        RequestId = requestId,
                        Reason = abortReason,
                    },
                });
            }

            hub.CloseStream(serverId, requestId, stream);
        }

        var text = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);

        await audit.WriteAsync(
            "server.container.logs_read",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { containerId = id, lines, bytes = text.Length, truncated }),
            actor.IpAddress,
            cancellationToken);

        return new ServerContainerLogsResponse(id, lines, text, truncated);
    }
}
