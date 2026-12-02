using System.Text;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>容器尾部日志：从代理流式读取并聚合成有上限的文本。</summary>
public sealed class ServerContainerLogService(
    CardoDbContext db,
    ServerAgentSessionHub hub)
{
    private const int MaxTotalChars = 1024 * 1024;

    public async Task<ServerContainerLogsResponse> ReadAsync(
        Guid serverId,
        string containerId,
        int? tail,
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

        var stream = await hub.OpenStreamAsync(serverId, requestId, new ServerMessage
        {
            FetchContainerLogs = new FetchContainerLogs
            {
                RequestId = requestId,
                ContainerId = id,
                TailLines = lines,
            },
        }, cancellationToken);

        var text = new StringBuilder();

        try
        {
            await foreach (var message in stream.Reader.ReadAllAsync(cancellationToken))
            {
                if (message.PayloadCase != AgentMessage.PayloadOneofCase.ContainerLogs)
                {
                    continue;
                }

                var chunk = message.ContainerLogs;
                if (!string.IsNullOrWhiteSpace(chunk.Error))
                {
                    throw new BusinessErrorException(502, "agent_container_logs_failed", chunk.Error);
                }

                if (text.Length < MaxTotalChars)
                {
                    text.Append(chunk.Data);
                }

                if (chunk.Eof)
                {
                    break;
                }
            }
        }
        finally
        {
            hub.CloseStream(serverId, requestId, stream);
        }

        return new ServerContainerLogsResponse(id, lines, text.ToString());
    }
}
