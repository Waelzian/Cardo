using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerManagementService
{
    public async Task<ServerResponse> UpdateAsync(
        Guid id,
        UpdateServerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        using var updateGate = await AcquireUpdateGateAsync(id, cancellationToken);

        var server = await GetEntityAsync(id, cancellationToken);
        var name = RequireName(request.Name);
        await EnsureNameAvailableAsync(name, id, cancellationToken);

        if (!ServerStatuses.IsValid(request.Status))
        {
            throw BusinessErrorException.Invalid("validation_failed", "服务器状态不合法。");
        }

        var previous = new
        {
            server.Name,
            server.Hostname,
            server.DisplayAddress,
            server.PrivateIp,
            server.TunnelIp,
            server.PublicIp,
            server.Tags,
            server.ReadOnly,
            server.MaintenanceMode,
            server.FilesEnabled,
            server.TerminalEnabled,
            server.ApprovalActions,
            server.Status,
        };

        server.Name = name;
        server.Hostname = Trim(request.Hostname, 255);
        server.DisplayAddress = Trim(request.DisplayAddress, 255);
        server.PrivateIp = Trim(request.PrivateIp, 256);
        server.TunnelIp = Trim(request.TunnelIp, 256);
        server.PublicIp = Trim(request.PublicIp, 256);
        server.Tags = ToJson(request.Tags);
        server.ReadOnly = request.ReadOnly;
        server.MaintenanceMode = request.MaintenanceMode;
        server.FilesEnabled = request.FilesEnabled;
        server.TerminalEnabled = request.TerminalEnabled;
        server.ApprovalActions = ToJson(DefaultApprovals(request.ApprovalActions));
        server.Status = request.Status;
        server.UpdatedAt = clock.UtcNow;

        var disabledTransition = false;
        var readOnlyTransition = false;
        var cancelledCommands = new List<ServerCommand>();

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            disabledTransition = previous.Status != ServerStatuses.Disabled
                                 && server.Status == ServerStatuses.Disabled;
            readOnlyTransition = !previous.ReadOnly
                                 && server.ReadOnly
                                 && server.Status == ServerStatuses.Active;
            if (disabledTransition || readOnlyTransition)
            {
                cancelledCommands = await commands.FailBlockedByServerStateAsync(
                    id,
                    disabledTransition,
                    readOnlyTransition && !disabledTransition,
                    actor,
                    cancellationToken);
            }

            var beforeJson = JsonSerializer.Serialize(previous);
            var afterJson = JsonSerializer.Serialize(new
            {
                server.Name,
                server.Hostname,
                server.DisplayAddress,
                server.PrivateIp,
                server.TunnelIp,
                server.PublicIp,
                server.Tags,
                server.ReadOnly,
                server.MaintenanceMode,
                server.FilesEnabled,
                server.TerminalEnabled,
                server.ApprovalActions,
                server.Status,
            });

            await audit.WriteAsync(
                "server.updated",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    before = previous,
                    after = new
                    {
                        server.Name,
                        server.Hostname,
                        server.DisplayAddress,
                        server.PrivateIp,
                        server.TunnelIp,
                        server.PublicIp,
                        server.Tags,
                        server.ReadOnly,
                        server.MaintenanceMode,
                        server.FilesEnabled,
                        server.TerminalEnabled,
                        server.ApprovalActions,
                        server.Status,
                    },
                }),
                actor.IpAddress,
                cancellationToken,
                beforeHash: Hash(beforeJson),
                afterHash: Hash(afterJson));

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("server_name_conflict", $"服务器名称 {name} 已存在。");
        }

        foreach (var command in cancelledCommands)
        {
            try
            {
                await commands.NotifyAgentCancelAsync(
                    id,
                    command.Id,
                    disabledTransition ? "server_disabled" : "server_read_only",
                    CancellationToken.None);
            }
            catch (Exception)
            {
                // 取消通知为尽力而为；代理离线时随连接断开自行终止。
            }
        }

        var configChanged = previous.ReadOnly != server.ReadOnly
                            || previous.FilesEnabled != server.FilesEnabled
                            || previous.TerminalEnabled != server.TerminalEnabled
                            || previous.Status != server.Status;

        if (previous.Status != server.Status
            || !string.Equals(previous.Name, server.Name, StringComparison.Ordinal))
        {
            certificates.InvalidateValidationCache(id);
        }

        var terminalRestrictionChanged =
            (previous.Status != server.Status && server.Status != ServerStatuses.Active)
            || (server.Status == ServerStatuses.Active && !previous.ReadOnly && server.ReadOnly)
            || (previous.TerminalEnabled && !server.TerminalEnabled);

        if (terminalRestrictionChanged)
        {
            var reason = disabledTransition
                ? "server_disabled"
                : server.ReadOnly
                    ? "server_read_only"
                    : "terminal_disabled";
            await CloseOpenTerminalsAsync(server.Id, reason, CancellationToken.None);
        }

        if (configChanged && server.Status == ServerStatuses.Active)
        {
            // 能力/只读变更实时下发；版本必须严格递增，发送失败保留待确认消息由心跳补发。
            var version = hub.NextConfigVersion(
                server.Id,
                (ulong)server.UpdatedAt.ToUnixTimeMilliseconds());

            _ = await hub.SendSessionConfigAsync(server.Id, new SessionConfigUpdate
            {
                ReadOnly = server.ReadOnly,
                FilesEnabled = server.FilesEnabled,
                TerminalEnabled = server.TerminalEnabled,
                ConfigVersion = version,
            }, cancellationToken);
        }

        if (previous.Status != ServerStatuses.Disabled && server.Status == ServerStatuses.Disabled)
        {
            // 停用：立即断开在线会话并置离线；证书保留，重新启用后代理按退避自动重连。
            hub.Disconnect(server.Id, "server_disabled");
            await runtime.MarkOfflineAsync(id, "server disabled", cancellationToken);
        }

        var agent = await runtime.GetAsync(id, cancellationToken);
        return ToResponse(server, agent);
    }
}
