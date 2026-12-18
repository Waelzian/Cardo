using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.ServerControl.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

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
}
