using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 实时日志流：SSE 转发代理的 log_follow bulk 流。客户端断开或达到字节上限时
/// 立即下发 CancelRequest，代理据此终止 journalctl/tail/docker logs 子进程。
/// </summary>
public sealed class ServerLogStreamService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit)
{
    private const long MaxStreamBytes = 64L * 1024 * 1024;

    public async Task StreamAsync(
        Guid serverId,
        string source,
        string target,
        int? tail,
        bool? follow,
        HttpContext context,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        if (server.Status != Cardo.Data.Entities.ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止读取日志。");
        }

        var logSource = (source ?? string.Empty).Trim().ToLowerInvariant();
        if (!ServerLogSources.IsValid(logSource))
        {
            throw BusinessErrorException.InvalidField(
                "log_source_invalid",
                "source",
                "日志源只能是 systemd、file 或 container。");
        }

        var value = (target ?? string.Empty).Trim();
        if (value.Length is 0 or > 1024)
        {
            throw BusinessErrorException.InvalidField(
                "log_target_invalid",
                "target",
                "日志目标必须为 1 到 1024 个字符。");
        }

        if (logSource == ServerLogSources.File)
        {
            EnsureFilesEnabled(server);
        }

        var lines = Math.Clamp(tail ?? 200, 1, 5000);
        // 容器源默认跟踪；systemd 天然跟随；文件源是否跟随由 follow 决定。
        var followValue = logSource switch
        {
            ServerLogSources.Systemd => true,
            ServerLogSources.Container => follow ?? true,
            _ => follow ?? true,
        };
        var requestId = Guid.NewGuid().ToString("N");

        await audit.WriteAsync(
            "server.log.stream_open",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { source = logSource, target = value, tail = lines }),
            actor.IpAddress,
            cancellationToken);

        var stream = await hub.OpenBulkStreamAsync(
            serverId,
            requestId,
            BulkStreamTypes.LogFollow,
            new ServerMessage
            {
                OpenLogStream = new OpenLogStream
                {
                    RequestId = requestId,
                    Source = logSource,
                    Target = value,
                    TailLines = lines,
                    Follow = followValue,
                },
            },
            cancellationToken);

        var response = context.Response;
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream; charset=utf-8";
        response.Headers.CacheControl = "no-cache, no-transform";
        response.Headers["X-Accel-Buffering"] = "no";

        var completed = false;
        var abortReason = "client_closed";
        long total = 0;

        try
        {
            await response.WriteAsync("retry: 5000\n\n", cancellationToken);

            await foreach (var chunk in stream.ReadAsync(cancellationToken))
            {
                if (chunk.Kind == BulkEventKind.Error)
                {
                    completed = true;
                    await WriteEventAsync(
                        response,
                        "error",
                        JsonSerializer.Serialize(new
                        {
                            code = chunk.ErrorCode,
                            message = chunk.ErrorMessage,
                        }),
                        cancellationToken);
                    return;
                }

                if (chunk.Kind == BulkEventKind.End)
                {
                    completed = true;
                    await WriteEventAsync(
                        response,
                        "end",
                        JsonSerializer.Serialize(new { totalBytes = chunk.TotalBytes }),
                        cancellationToken);
                    return;
                }

                if (chunk.Data.Length == 0)
                {
                    continue;
                }

                total += chunk.Data.Length;
                if (total > MaxStreamBytes)
                {
                    abortReason = "limit";
                    await WriteEventAsync(
                        response,
                        "error",
                        JsonSerializer.Serialize(new
                        {
                            code = "stream_limit",
                            message = "日志流达到 64MB 上限，已停止。",
                        }),
                        cancellationToken);
                    return;
                }

                await WriteEventAsync(
                    response,
                    "chunk",
                    JsonSerializer.Serialize(new
                    {
                        chunk = Convert.ToBase64String(chunk.Data.Span),
                    }),
                    cancellationToken);
            }
        }
        finally
        {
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
    }

    private static async Task WriteEventAsync(
        HttpResponse response,
        string eventName,
        string json,
        CancellationToken cancellationToken)
    {
        var payload = new StringBuilder(json.Length + 32)
            .Append("event: ").Append(eventName).Append('\n')
            .Append("data: ").Append(json).Append("\n\n")
            .ToString();

        await response.WriteAsync(payload, Encoding.UTF8, cancellationToken);
        await response.Body.FlushAsync(cancellationToken);
    }
}
