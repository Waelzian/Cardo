using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Security;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>服务器管理面：增删改查、入网 token 与代理证书撤销。</summary>
public sealed partial class ServerManagementService(
    CardoDbContext db,
    NodeGrantService grants,
    ServerAgentRuntimeStore runtime,
    ServerAgentCertificateService certificates,
    ServerAgentSessionHub hub,
    ServerCommandService commands,
    AuditEventWriter audit,
    IClock clock,
    IEnumerable<INodeDeletionGuard> deletionGuards)
{
    public async Task<ServerResponse> CreateAsync(
        CreateServerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var name = RequireName(request.Name);
        await EnsureNameAvailableAsync(name, null, cancellationToken);

        var now = clock.UtcNow;
        var server = new ServerNode
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Hostname = Trim(request.Hostname, 255),
            DisplayAddress = Trim(request.DisplayAddress, 255),
            PrivateIp = Trim(request.PrivateIp, 256),
            TunnelIp = Trim(request.TunnelIp, 256),
            PublicIp = Trim(request.PublicIp, 256),
            Tags = ToJson(request.Tags),
            ReadOnly = request.ReadOnly ?? ServerDefaults.Create().ReadOnly,
            MaintenanceMode = request.MaintenanceMode ?? ServerDefaults.Create().MaintenanceMode,
            FilesEnabled = request.FilesEnabled ?? ServerDefaults.Create().FilesEnabled,
            TerminalEnabled = request.TerminalEnabled ?? ServerDefaults.Create().TerminalEnabled,
            ApprovalActions = ToJson(DefaultApprovals(request.ApprovalActions)),
            Status = ServerStatuses.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Servers.Add(server);
        grants.AddDefaultGrant(server.Id, actor.Id, now);

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.created",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new { server.Name }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("server_name_conflict", $"服务器名称 {name} 已存在。");
        }

        return ToResponse(server, null);
    }

    public async Task<ServerResponse> UpdateAsync(
        Guid id,
        UpdateServerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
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

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            var disabledTransition = previous.Status != ServerStatuses.Disabled
                                     && server.Status == ServerStatuses.Disabled;
            var readOnlyTransition = !previous.ReadOnly
                                     && server.ReadOnly
                                     && server.Status == ServerStatuses.Active;
            if (disabledTransition || readOnlyTransition)
            {
                await commands.FailBlockedByServerStateAsync(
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

        if (previous.Status != ServerStatuses.Disabled && server.Status == ServerStatuses.Disabled)
        {
            // 停用：立即断开在线会话并置离线；证书保留，重新启用后代理按退避自动重连。
            hub.Disconnect(server.Id, "server_disabled");
            await runtime.MarkOfflineAsync(id, "server disabled", cancellationToken);
        }

        var configChanged = previous.ReadOnly != server.ReadOnly
                            || previous.FilesEnabled != server.FilesEnabled
                            || previous.TerminalEnabled != server.TerminalEnabled
                            || previous.Status != server.Status;

        if (previous.Status != server.Status || !string.Equals(previous.Name, server.Name, StringComparison.Ordinal))
        {
            certificates.InvalidateValidationCache(id);
        }

        if (configChanged && server.Status == ServerStatuses.Active)
        {
            // 能力/只读变更实时下发；版本必须严格递增，同一毫秒内的多次修改才不会被代理忽略。
            var version = hub.NextConfigVersion(
                server.Id,
                (ulong)server.UpdatedAt.ToUnixTimeMilliseconds());

            try
            {
                await hub.SendAsync(server.Id, new ServerMessage
                {
                    SessionConfigUpdate = new SessionConfigUpdate
                    {
                        ReadOnly = server.ReadOnly,
                        FilesEnabled = server.FilesEnabled,
                        TerminalEnabled = server.TerminalEnabled,
                        ConfigVersion = version,
                    },
                }, cancellationToken);
            }
            catch (BusinessErrorException)
            {
                // 代理离线或出站队列不可用：重连后的 SessionAck 会下发最新配置。
            }
        }

        var agent = await runtime.GetAsync(id, cancellationToken);
        return ToResponse(server, agent);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var server = await GetEntityAsync(id, cancellationToken);

        foreach (var guard in deletionGuards)
        {
            await guard.EnsureCanDeleteAsync(id, cancellationToken);
        }

        var now = clock.UtcNow;

        server.DeletedAt = now;
        server.UpdatedAt = now;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await commands.FailBlockedByServerStateAsync(
                id,
                disabled: true,
                readOnly: false,
                actor,
                cancellationToken);

            await audit.WriteAsync(
                "server.deleted",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new { server.Name }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        await certificates.RevokeAsync(id, cancellationToken);
        await hub.TerminateAsync(id, "server_deleted", cancellationToken);
        await runtime.MarkOfflineAsync(id, "server deleted", cancellationToken);
    }
}
