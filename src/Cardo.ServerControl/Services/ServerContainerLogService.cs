using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>容器尾部日志：从代理流式读取并聚合成有上限的文本。</summary>
public sealed class ServerContainerLogService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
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
        var exists = await db.Servers.AnyAsync(
            x => x.Id == serverId && x.DeletedAt == null,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("服务器");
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

        try
        {
            await foreach (var chunk in stream.ReadAsync(cancellationToken))
            {
                if (chunk.Kind == BulkEventKind.Error)
                {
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
                    break;
                }
            }
        }
        finally
        {
            hub.CloseStream(serverId, requestId, stream);
        }

        var text = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);

        await audit.WriteAsync(
            "server.container.logs_read",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { containerId = id, lines, bytes = text.Length }),
            actor.IpAddress,
            cancellationToken);

        return new ServerContainerLogsResponse(id, lines, text.ToString());
    }
}
