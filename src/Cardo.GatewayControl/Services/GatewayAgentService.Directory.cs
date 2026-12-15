using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAgentService
{
    public async Task<AgentListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayAgents
            .AsNoTracking()
            .Include(x => x.Instance)
            .Where(x => x.DeploymentId == deploymentId)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var offlineAfter = clock.UtcNow.AddSeconds(-options.Value.OfflineAfterSeconds);

        return new AgentListResponse(
            deploymentId,
            rows.Select(x => ToResponse(x, offlineAfter)).ToList());
    }

    public async Task<AgentResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.GatewayAgents
                      .AsNoTracking()
                      .Include(x => x.Instance)
                      .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("网关代理");

        return ToResponse(row, clock.UtcNow.AddSeconds(-options.Value.OfflineAfterSeconds));
    }

    public async Task<GatewayAgent> GetEntityAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayAgents.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关代理");

    public async Task RevokeAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var row = await db.GatewayAgents.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("网关代理");

        if (row.Status == GatewayAgentStatuses.Revoked)
        {
            return;
        }

        var now = clock.UtcNow;
        var revokedInstanceId = row.InstanceId;
        row.Status = GatewayAgentStatuses.Revoked;
        row.RevokedAt = now;
        row.UpdatedAt = now;

        if (revokedInstanceId is { } instanceId)
        {
            var instance = await db.GatewayInstances
                .FirstOrDefaultAsync(x => x.Id == instanceId, cancellationToken);

            if (instance is not null)
            {
                instance.AgentMode = GatewayAgentModes.None;
                instance.UpdatedAt = now;
            }

            // 取消绑定，允许新代理重新入网同一实例。
            row.InstanceId = null;
        }

        await db.GatewayAgentCommands
            .Where(x => x.AgentId == id
                        && (x.Status == AgentCommandStatuses.Queued
                            || x.Status == AgentCommandStatuses.Claimed))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, AgentCommandStatuses.Canceled)
                    .SetProperty(x => x.FinishedAt, now),
                cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.agent.revoked",
            actor.Id,
            actor.Name,
            "gateway_agent",
            row.Id.ToString(),
            JsonSerializer.Serialize(new { name = row.Name, instanceId = revokedInstanceId }),
            actor.IpAddress,
            cancellationToken);

        await sessions.TerminateAsync(row.Id, "revoked", closeStream: true, cancellationToken);
    }

    public async Task DrainAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var row = await db.GatewayAgents.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("网关代理");

        if (row.Status == GatewayAgentStatuses.Revoked)
        {
            throw BusinessErrorException.Conflict("agent_revoked", "网关代理已撤销，不能再排空。");
        }

        if (row.Status == GatewayAgentStatuses.Draining)
        {
            return;
        }

        var now = clock.UtcNow;
        row.Status = GatewayAgentStatuses.Draining;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.agent.drained",
            actor.Id,
            actor.Name,
            "gateway_agent",
            row.Id.ToString(),
            JsonSerializer.Serialize(new { name = row.Name, instanceId = row.InstanceId }),
            actor.IpAddress,
            cancellationToken);

        await sessions.TerminateAsync(row.Id, "draining", closeStream: false, cancellationToken);
    }

    private AgentResponse ToResponse(GatewayAgent row, DateTimeOffset offlineAfter)
        => new(
            row.Id,
            row.DeploymentId,
            row.Name,
            row.Status,
            row.AgentVersion,
            row.Os,
            row.Arch,
            row.Capabilities,
            row.CertificateSerial,
            row.CertificateExpiresAt,
            row.LastSeenAt,
            (row.Status is GatewayAgentStatuses.Active or GatewayAgentStatuses.Draining)
            && row.LastSeenAt is { } seen
            && seen >= offlineAfter,
            row.LastError,
            row.EnrolledAt,
            row.RevokedAt,
            row.InstanceId,
            row.Instance?.Name,
            row.LastErrorCode,
            row.LastErrorAt,
            row.ReenrollRequiredAt is not null);
}
