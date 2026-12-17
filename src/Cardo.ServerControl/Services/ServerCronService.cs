using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>
/// Cardo 托管的 cron 任务（/etc/cron.d/cardo-*）。代理侧校验表达式与文件名，
/// 面板侧再做一次长度与字符检查，并记录审计。
/// </summary>
public sealed class ServerCronService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async Task<ServerCronListResponse> ListAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await RequireServerAsync(db, serverId, cancellationToken);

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
        EnsureWritable(server);

        var name = RequireText(request.Name, "name", "名称", 64);
        var schedule = RequireSchedule(request.Schedule);
        var command = RequireCommand(request.Command);

        var requestId = Guid.NewGuid().ToString("N");

        try
        {
            var response = await hub.RequestAsync(
                serverId,
                requestId,
                new ServerMessage
                {
                    CronSaveRequest = new CronSaveRequest
                    {
                        RequestId = requestId,
                        Id = (request.Id ?? string.Empty).Trim(),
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
            await WriteFailureAsync("server.cron.save", serverId, actor, name, ex.Message, CancellationToken.None);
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
        EnsureWritable(server);

        var requestId = Guid.NewGuid().ToString("N");
        var trimmedId = (id ?? string.Empty).Trim();

        try
        {
            var response = await hub.RequestAsync(
                serverId,
                requestId,
                new ServerMessage
                {
                    CronDeleteRequest = new CronDeleteRequest
                    {
                        RequestId = requestId,
                        Id = trimmedId,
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
                JsonSerializer.Serialize(new { id = trimmedId }),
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

    private static void EnsureWritable(ServerNode server)
    {
        if (server.Status != ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止修改定时任务。");
        }

        if (server.ReadOnly)
        {
            throw BusinessErrorException.Conflict("read_only", "服务器处于只读模式，禁止修改定时任务。");
        }
    }

    private static string RequireText(string? value, string field, string label, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();

        if (text.Length is 0 || text.Length > maxLength || text.Any(char.IsControl))
        {
            throw BusinessErrorException.InvalidField(
                "validation_failed",
                field,
                $"{label}必须为 1 到 {maxLength} 个字符且不能包含控制字符。");
        }

        return text;
    }

    private static string RequireSchedule(string? value)
    {
        var schedule = (value ?? string.Empty).Trim();
        var fields = schedule.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (fields.Length != 5)
        {
            throw BusinessErrorException.InvalidField(
                "cron_schedule_invalid",
                "schedule",
                "cron 表达式必须包含 5 段（分 时 日 月 周）。");
        }

        foreach (var field in fields)
        {
            if (field.Length > 32)
            {
                throw BusinessErrorException.InvalidField(
                    "cron_schedule_invalid",
                    "schedule",
                    "cron 表达式字段过长。");
            }

            foreach (var character in field)
            {
                if (char.IsAsciiDigit(character) || character is '*' or '/' or ',' or '-')
                {
                    continue;
                }

                throw BusinessErrorException.InvalidField(
                    "cron_schedule_invalid",
                    "schedule",
                    "cron 表达式包含非法字符。");
            }
        }

        return string.Join(' ', fields);
    }

    private static string RequireCommand(string? value)
    {
        var command = (value ?? string.Empty).Trim();

        if (command.Length is 0 or > 1024 || command.Contains('\n') || command.Contains('\r'))
        {
            throw BusinessErrorException.InvalidField(
                "cron_command_invalid",
                "command",
                "命令必须为 1 到 1024 个字符且不能包含换行。");
        }

        return command;
    }

    private static ServerCronEntryResponse ToResponse(CronEntry entry)
        => new(entry.Id, entry.Name, entry.Schedule, entry.Command, entry.User, entry.Enabled, entry.File);
}
