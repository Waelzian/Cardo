using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>
/// Cardo 托管的 cron 任务（/etc/cron.d/cardo-*）。代理侧校验表达式与文件名，
/// 面板侧再做一次长度、范围与字符检查，并记录审计。
/// </summary>
public sealed partial class ServerCronService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit,
    ServerAgentRuntimeStore runtime)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async Task<ServerCronListResponse> ListAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        if (server.Status != ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止读取定时任务。");
        }

        if (await ServerCapabilityGate.CheckCronAsync(runtime, serverId, cancellationToken) is { } capabilityError)
        {
            throw capabilityError;
        }

        var requestId = Guid.NewGuid().ToString("N");
        var response = await hub.RequestAsync(
            serverId,
            requestId,
            new ServerMessage
            {
                CronListRequest = new CronListRequest { RequestId = requestId },
            },
            Timeout,
            cancellationToken);

        if (response.PayloadCase != AgentMessage.PayloadOneofCase.CronListResult)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的 cron 列表。");
        }

        var result = response.CronListResult;
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            throw ServerHostSupport.MapAgentError(result.ErrorCode, result.Error);
        }

        return new ServerCronListResponse(
            result.Entries.Select(ToResponse).ToList());
    }

    public async Task<ServerCronEntryResponse> SaveAsync(
        Guid serverId,
        SaveServerCronRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        var name = RequireText(request.Name, "name", "名称", 64);
        string? failureTarget = name;

        try
        {
            EnsureWritable(server);

            if (await ServerCapabilityGate.CheckCronAsync(runtime, serverId, cancellationToken) is { } capabilityError)
            {
                throw capabilityError;
            }

            var schedule = RequireSchedule(request.Schedule);
            var command = RequireCommand(request.Command);
            // 未携带 ID 时由服务端生成 ID，并保证同一次请求的写入与响应复用同一个值。
            var cronId = RequireCronId(request.Id, generate: true);
            failureTarget = cronId;

            var requestId = Guid.NewGuid().ToString("N");
            var response = await hub.RequestAsync(
                serverId,
                requestId,
                new ServerMessage
                {
                    CronSaveRequest = new CronSaveRequest
                    {
                        RequestId = requestId,
                        Id = cronId,
                        Name = name,
                        Schedule = schedule,
                        Command = command,
                        Enabled = request.Enabled,
                    },
                },
                Timeout,
                cancellationToken);

            if (response.PayloadCase != AgentMessage.PayloadOneofCase.CronSaveResult)
            {
                throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的 cron 保存结果。");
            }

            var result = response.CronSaveResult;
            if (!string.IsNullOrWhiteSpace(result.Error) || result.Entry is null)
            {
                throw ServerHostSupport.MapAgentError(
                    result.ErrorCode,
                    string.IsNullOrWhiteSpace(result.Error) ? "保存 cron 任务失败。" : result.Error);
            }

            await audit.WriteAsync(
                "server.cron.save",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new
                {
                    id = result.Entry.Id,
                    name = result.Entry.Name,
                    schedule = result.Entry.Schedule,
                    enabled = result.Entry.Enabled,
                }),
                actor.IpAddress,
                cancellationToken);

            return ToResponse(result.Entry);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await WriteFailureAsync("server.cron.save", serverId, actor, failureTarget, ex.Message, CancellationToken.None);
            throw;
        }
    }

    public async Task DeleteAsync(
        Guid serverId,
        string id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        var trimmedId = (id ?? string.Empty).Trim();

        try
        {
            EnsureWritable(server);

            if (await ServerCapabilityGate.CheckCronAsync(runtime, serverId, cancellationToken) is { } capabilityError)
            {
                throw capabilityError;
            }

            var normalizedId = RequireCronId(trimmedId, generate: false);
            var requestId = Guid.NewGuid().ToString("N");
            var response = await hub.RequestAsync(
                serverId,
                requestId,
                new ServerMessage
                {
                    CronDeleteRequest = new CronDeleteRequest
                    {
                        RequestId = requestId,
                        Id = normalizedId,
                    },
                },
                Timeout,
                cancellationToken);

            if (response.PayloadCase != AgentMessage.PayloadOneofCase.CronDeleteResult)
            {
                throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的 cron 删除结果。");
            }

            var result = response.CronDeleteResult;
            if (!result.Success)
            {
                throw ServerHostSupport.MapAgentError(
                    result.ErrorCode,
                    string.IsNullOrWhiteSpace(result.Error) ? "删除 cron 任务失败。" : result.Error);
            }

            await audit.WriteAsync(
                "server.cron.delete",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { id = normalizedId }),
                actor.IpAddress,
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await WriteFailureAsync("server.cron.delete", serverId, actor, trimmedId, ex.Message, CancellationToken.None);
            throw;
        }
    }

    private async Task WriteFailureAsync(
        string action,
        Guid serverId,
        Actor actor,
        string? target,
        string error,
        CancellationToken cancellationToken)
        => await audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { target, success = false, error }),
            actor.IpAddress,
            cancellationToken,
            result: "failure");

    private static ServerCronEntryResponse ToResponse(CronEntry entry)
        => new(entry.Id, entry.Name, entry.Schedule, entry.Command, entry.User, entry.Enabled, entry.File);
}
