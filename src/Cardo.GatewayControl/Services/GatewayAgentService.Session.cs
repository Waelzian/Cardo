using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAgentService
{
    public async Task<GatewaySessionOpenResult> OpenSessionAsync(
        Guid agentId,
        string? agentVersion,
        string? os,
        string? arch,
        string runtimeManifest,
        long configRevision,
        CancellationToken cancellationToken)
    {
        var agent = await db.GatewayAgents
                        .FirstOrDefaultAsync(x => x.Id == agentId, cancellationToken)
                    ?? throw BusinessErrorException.NotFound("网关代理");

        if (agent.Status == GatewayAgentStatuses.Revoked
            || !await db.GatewayDeployments.AnyAsync(
                x => x.Id == agent.DeploymentId && x.DeletedAt == null,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("agent_revoked", "网关代理已撤销或部署已下线。");
        }

        var now = clock.UtcNow;
        agent.AgentVersion = Trim(agentVersion, 50) ?? agent.AgentVersion;
        agent.Os = Trim(os, 50) ?? agent.Os;
        agent.Arch = Trim(arch, 50) ?? agent.Arch;

        if (!string.IsNullOrWhiteSpace(runtimeManifest))
        {
            await ApplyManifestAsync(agent, runtimeManifest, now, cancellationToken);
        }

        if (agent.Status == GatewayAgentStatuses.Pending)
        {
            agent.Status = GatewayAgentStatuses.Active;
        }

        agent.LastSeenAt = now;
        agent.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await EnsureReenrollFlagAsync(agent, now, cancellationToken);

        var profile = await db.GatewayStreamProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == agent.DeploymentId, cancellationToken);

        return new GatewaySessionOpenResult(
            Guid.NewGuid().ToString("N"),
            3,
            options.Value.HeartbeatSeconds,
            profile?.Revision ?? 0,
            ["commands", "events", "heartbeat", "cancel"],
            agent.Status,
            now);
    }

    public async Task<GatewayHeartbeatResult> HeartbeatFromProtocolAsync(
        Guid agentId,
        GatewayHeartbeatUpdate update,
        CancellationToken cancellationToken)
    {
        var agent = await db.GatewayAgents
                        .FirstOrDefaultAsync(x => x.Id == agentId, cancellationToken)
                    ?? throw BusinessErrorException.NotFound("网关代理");

        if (agent.Status == GatewayAgentStatuses.Revoked
            || !await db.GatewayDeployments.AnyAsync(
                x => x.Id == agent.DeploymentId && x.DeletedAt == null,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("agent_revoked", "网关代理已撤销或部署已下线。");
        }

        var now = clock.UtcNow;
        agent.LastSeenAt = now;
        agent.UpdatedAt = now;

        if (agent.Status == GatewayAgentStatuses.Pending)
        {
            agent.Status = GatewayAgentStatuses.Active;
        }

        if (!string.IsNullOrWhiteSpace(update.RuntimeManifest))
        {
            await ApplyManifestAsync(agent, update.RuntimeManifest, now, cancellationToken);
        }

        ApplyLastError(agent, update.LastErrorCode, update.LastErrorMessage, update.LastErrorAt, now);

        await db.SaveChangesAsync(cancellationToken);
        await EnsureReenrollFlagAsync(agent, now, cancellationToken);

        var pending = await db.GatewayAgentCommands.CountAsync(
            x => x.AgentId == agent.Id && x.Status == AgentCommandStatuses.Queued,
            cancellationToken);
        var profile = await db.GatewayStreamProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == agent.DeploymentId, cancellationToken);

        return new GatewayHeartbeatResult(
            now,
            pending,
            profile?.Revision ?? 0,
            agent.Status == GatewayAgentStatuses.Draining);
    }

    public async Task ApplyEventsAsync(
        Guid agentId,
        IReadOnlyList<GatewayAgentEventInput> events,
        bool replay,
        CancellationToken cancellationToken)
    {
        if (events.Count == 0)
        {
            return;
        }

        var agent = await db.GatewayAgents
                        .FirstOrDefaultAsync(x => x.Id == agentId, cancellationToken)
                    ?? throw BusinessErrorException.NotFound("网关代理");
        if (agent.Status == GatewayAgentStatuses.Revoked)
        {
            return;
        }

        var latest = events
            .Where(x => !string.IsNullOrWhiteSpace(x.Code) || !string.IsNullOrWhiteSpace(x.Message))
            .LastOrDefault();

        if (latest is null)
        {
            return;
        }

        // 历史事件补发不能覆盖已清除或更新的实时错误状态。
        if (replay && (agent.LastErrorAt is null || latest.At <= agent.LastErrorAt))
        {
            return;
        }

        var now = clock.UtcNow;
        ApplyLastError(
            agent,
            latest.Code,
            latest.Message,
            latest.At == default ? now : latest.At,
            now);
        agent.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ApplyManifestAsync(
        GatewayAgent agent,
        string capabilitiesJson,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var tooLarge = capabilitiesJson.Length > 20_000;
        string? parseError = "manifest_too_large";
        if (!tooLarge)
        {
            GatewayRuntimeManifestReader.TryParse(capabilitiesJson, out _, out parseError);
        }

        if (tooLarge || parseError is not null)
        {
            agent.LastErrorCode = tooLarge ? "manifest_too_large" : (parseError ?? "manifest_invalid");
            agent.LastError = "网关代理上报的运行时能力清单不合法。";
            agent.LastErrorAt = now;
            return;
        }

        agent.Capabilities = capabilitiesJson;
        await ApplyRuntimeSnapshotAsync(agent, capabilitiesJson, now, cancellationToken);
    }

    private async Task ApplyRuntimeSnapshotAsync(
        GatewayAgent agent,
        string capabilitiesJson,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (agent.InstanceId is not { } instanceId)
        {
            return;
        }

        var instance = await db.GatewayInstances
            .FirstOrDefaultAsync(x => x.Id == instanceId && x.DeletedAt == null, cancellationToken);

        if (instance is not null)
        {
            GatewayAgentRuntimeWriter.Apply(instance, capabilitiesJson, now);
        }
    }

    private static void ApplyLastError(
        GatewayAgent agent,
        string? code,
        string? message,
        DateTimeOffset? at,
        DateTimeOffset now)
    {
        var trimmedCode = Trim(code, 64);
        var trimmedMessage = Trim(message, 1000);

        if (trimmedCode is null && trimmedMessage is null)
        {
            agent.LastError = null;
            agent.LastErrorCode = null;
            agent.LastErrorAt = null;
            return;
        }

        agent.LastErrorCode = trimmedCode ?? "agent_error";
        agent.LastError = trimmedMessage ?? trimmedCode;
        agent.LastErrorAt = at ?? now;
    }

    private async Task EnsureReenrollFlagAsync(
        GatewayAgent agent,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (agent.Status == GatewayAgentStatuses.Revoked
            || agent.ReenrollRequiredAt is not null
            || agent.CertificateExpiresAt is not { } expires
            || expires > now.AddHours(24))
        {
            return;
        }

        agent.ReenrollRequiredAt = now;
        await audit.WriteAsync(
            "gateway.agent.reenroll_required",
            null,
            "agent",
            "gateway_agent",
            agent.Id.ToString(),
            JsonSerializer.Serialize(new { name = agent.Name, expiresAt = expires }),
            null,
            cancellationToken);
    }
}
