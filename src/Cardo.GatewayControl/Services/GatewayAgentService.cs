using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>代理入网、心跳、命令领取/回报与证书续期。</summary>
public sealed class GatewayAgentService(
    CardoDbContext db,
    GatewayAgentCertificateService certificates,
    GatewaySecretProtector protector,
    AuditEventWriter audit,
    IOptions<GatewayAgentOptions> options,
    IClock clock)
{
    public async Task<AgentEnrollmentTokenResponse> CreateEnrollmentTokenAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(
                                 x => x.Id == deploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.AgentEnroll);
        await certificates.EnsureCaAsync(cancellationToken);

        var token = GatewayAgentCertificateService.GenerateToken();
        var now = clock.UtcNow;
        var expiresAt = now.AddMinutes(15);

        db.GatewayAgentEnrollmentTokens.Add(new GatewayAgentEnrollmentToken
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            TokenHash = GatewayAgentCertificateService.HashToken(token),
            ExpiresAt = expiresAt,
            CreatedBy = actor.Id,
            CreatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        var info = certificates.GetEnrollmentInfo();

        await audit.WriteAsync(
            "gateway.plugin_agent.enrollment_token_created",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new { expiresAt }),
            actor.IpAddress,
            cancellationToken);

        return new AgentEnrollmentTokenResponse(token, expiresAt, info.PanelUrl, info.ServerCertificateSha256);
    }

    public async Task<AgentEnrollmentResponse> EnrollAsync(
        AgentEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        var token = (request.Token ?? string.Empty).Trim();
        var name = (request.Name ?? string.Empty).Trim();

        if (token.Length == 0 || name.Length is 0 or > 100)
        {
            throw BusinessErrorException.Invalid("agent_token_invalid", "入网 token 或代理名称不合法。");
        }

        var hash = GatewayAgentCertificateService.HashToken(token);
        var now = clock.UtcNow;
        var row = await db.GatewayAgentEnrollmentTokens
                      .FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken)
                  ?? throw BusinessErrorException.Invalid("agent_token_invalid", "入网 token 无效。");

        if (row.UsedAt is not null || row.ExpiresAt <= now)
        {
            throw BusinessErrorException.Invalid("agent_token_invalid", "入网 token 已使用或已过期。");
        }

        var deployment = await db.GatewayDeployments
                             .FirstOrDefaultAsync(
                                 x => x.Id == row.DeploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.Invalid("agent_token_invalid", "部署不存在。");

        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.AgentEnroll);

        if (await db.GatewayAgents.AnyAsync(
                x => x.DeploymentId == deployment.Id && x.Name == name,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("agent_name_conflict", $"代理名称 {name} 已存在。");
        }

        var agent = new GatewayAgent
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            Name = name,
            Status = GatewayAgentStatuses.Active,
            AgentVersion = Trim(request.AgentVersion, 50),
            Os = Trim(request.Os, 50),
            Arch = Trim(request.Arch, 50),
            EnrolledAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };

        var signed = await certificates.SignAsync(agent.Id, request.CsrPem, cancellationToken);
        agent.CertificateSerial = signed.Serial;
        agent.CertificateExpiresAt = signed.ExpiresAt;

        // 目标模型是 1 代理 1 实例；部署只有一个实例时自动绑定，多个实例等后续显式指定。
        var instances = await db.GatewayInstances
            .Where(x => x.DeploymentId == deployment.Id && x.DeletedAt == null)
            .OrderBy(x => x.CreatedAt)
            .Take(2)
            .ToListAsync(cancellationToken);

        if (instances.Count == 1
            && await db.GatewayAgents.AllAsync(
                x => x.InstanceId != instances[0].Id,
                cancellationToken))
        {
            agent.InstanceId = instances[0].Id;
            instances[0].AgentMode = GatewayAgentModes.External;
            instances[0].UpdatedAt = now;
        }

        db.GatewayAgents.Add(agent);
        row.UsedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_agent.enrolled",
            row.CreatedBy,
            "agent-enrollment",
            "gateway_agent",
            agent.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                name = agent.Name,
                deploymentId = deployment.Id,
                instanceId = agent.InstanceId,
            }),
            null,
            cancellationToken);

        return new AgentEnrollmentResponse(
            agent.Id,
            deployment.Id,
            signed.CertificatePem,
            certificates.GetEnrollmentInfo().ServerCertificatePem,
            options.Value.HeartbeatSeconds);
    }

    public async Task<AgentListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayAgents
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
        var row = await GetEntityAsync(id, cancellationToken);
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

        row.Status = GatewayAgentStatuses.Revoked;
        row.RevokedAt = clock.UtcNow;
        row.UpdatedAt = clock.UtcNow;

        await db.GatewayAgentCommands
            .Where(x => x.AgentId == id
                        && (x.Status == AgentCommandStatuses.Queued
                            || x.Status == AgentCommandStatuses.Claimed))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, AgentCommandStatuses.Canceled)
                    .SetProperty(x => x.FinishedAt, clock.UtcNow),
                cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_agent.revoked",
            actor.Id,
            actor.Name,
            "gateway_agent",
            row.Id.ToString(),
            JsonSerializer.Serialize(new { name = row.Name }),
            actor.IpAddress,
            cancellationToken);
    }

    public async Task<AgentHeartbeatResponse> HeartbeatAsync(
        GatewayAgent agent,
        AgentHeartbeatRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        agent.AgentVersion = Trim(request.AgentVersion, 50) ?? agent.AgentVersion;
        agent.Os = Trim(request.Os, 50) ?? agent.Os;
        agent.Arch = Trim(request.Arch, 50) ?? agent.Arch;
        agent.LastSeenAt = now;
        agent.LastError = Trim(request.LastError, 1000);
        agent.UpdatedAt = now;

        if (request.Capabilities is { } capabilities)
        {
            agent.Capabilities = Truncate(capabilities.GetRawText(), 20000);
        }

        await db.SaveChangesAsync(cancellationToken);

        var pending = await db.GatewayAgentCommands.CountAsync(
            x => x.AgentId == agent.Id && x.Status == AgentCommandStatuses.Queued,
            cancellationToken);

        var profile = await db.GatewayStreamProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == agent.DeploymentId, cancellationToken);

        return new AgentHeartbeatResponse(now, pending, profile?.Revision);
    }

    public async Task<AgentCommandEnvelope?> ClaimAsync(
        GatewayAgent agent,
        int waitSeconds,
        CancellationToken cancellationToken)
    {
        var timeout = Math.Clamp(waitSeconds, 0, 30);
        var deadline = clock.UtcNow.AddSeconds(timeout);

        while (true)
        {
            var command = await TryClaimAsync(agent, cancellationToken);

            if (command is not null)
            {
                return ToEnvelope(command);
            }

            if (clock.UtcNow >= deadline)
            {
                return null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

    public async Task<GatewayAgentCommand> ReportResultAsync(
        GatewayAgent agent,
        Guid commandId,
        AgentCommandResultRequest request,
        CancellationToken cancellationToken)
    {
        var command = await db.GatewayAgentCommands
                          .FirstOrDefaultAsync(
                              x => x.Id == commandId && x.AgentId == agent.Id,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("代理命令");

        if (AgentCommandStatuses.IsTerminal(command.Status))
        {
            return command;
        }

        var now = clock.UtcNow;
        var succeeded = string.Equals(request.Status, "succeeded", StringComparison.OrdinalIgnoreCase);

        command.Status = succeeded ? AgentCommandStatuses.Succeeded : AgentCommandStatuses.Failed;
        command.Result = request.Result is { } result ? Truncate(result.GetRawText(), 20000) : null;
        command.Error = TrimError(request.Error, succeeded);
        command.FinishedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        return command;
    }

    public async Task<(byte[] Archive, string FileName)> DownloadPackageAsync(
        GatewayAgent agent,
        Guid versionId,
        Guid commandId,
        CancellationToken cancellationToken)
    {
        var command = await db.GatewayAgentCommands
                          .AsNoTracking()
                          .FirstOrDefaultAsync(
                              x => x.Id == commandId && x.AgentId == agent.Id,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("代理命令");

        if (command.Status is not (AgentCommandStatuses.Claimed or AgentCommandStatuses.Queued))
        {
            throw BusinessErrorException.Conflict("agent_command_invalid", "命令已结束，不能再下载插件包。");
        }

        if (!command.Payload.Contains(versionId.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessErrorException.Invalid("agent_command_invalid", "命令与插件版本不匹配。");
        }

        var version = await db.GatewayPluginPackVersions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == versionId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("插件版本");

        if (version.ArchiveCiphertext is not { Length: > 0 })
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_missing", "该版本没有二进制归档。");
        }

        var archive = protector.UnprotectPluginArchive(version.ArchiveCiphertext);
        var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(archive))
            .ToLowerInvariant();

        if (!string.Equals(actual, version.ArchiveSha256, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_corrupt", "插件归档校验失败。");
        }

        return (archive, $"plugin-{version.Version}.tar.gz");
    }

    public async Task<AgentCertificateResponse> RenewAsync(
        GatewayAgent agent,
        string csrPem,
        CancellationToken cancellationToken)
    {
        var signed = await certificates.SignAsync(agent.Id, csrPem, cancellationToken);
        var now = clock.UtcNow;

        agent.PreviousCertificateSerial = agent.CertificateSerial;
        agent.PreviousCertificateExpiresAt = now.Add(GatewayAgentCertificateService.RenewalGracePeriod);
        agent.CertificateSerial = signed.Serial;
        agent.CertificateExpiresAt = signed.ExpiresAt;
        agent.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_agent.certificate_renewed",
            null,
            "agent",
            "gateway_agent",
            agent.Id.ToString(),
            JsonSerializer.Serialize(new { name = agent.Name }),
            null,
            cancellationToken);

        return new AgentCertificateResponse(signed.CertificatePem, signed.ExpiresAt);
    }

    private async Task<GatewayAgentCommand?> TryClaimAsync(
        GatewayAgent agent,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var now = clock.UtcNow;
        var command = await db.GatewayAgentCommands
            .FromSqlInterpolated($"""
                SELECT * FROM gateway.agent_commands
                WHERE agent_id = {agent.Id} AND status = 'queued'
                ORDER BY created_at
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .FirstOrDefaultAsync(cancellationToken);

        if (command is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        command.Status = AgentCommandStatuses.Claimed;
        command.ClaimedAt = now;
        command.LeaseUntil = now.AddSeconds(options.Value.CommandTimeoutSeconds);
        command.Attempts += 1;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return command;
    }

    private AgentCommandEnvelope ToEnvelope(GatewayAgentCommand command)
    {
        using var payload = JsonDocument.Parse(command.Payload);

        return new AgentCommandEnvelope(
            command.Id,
            command.Kind,
            command.CreatedAt,
            command.LeaseUntil ?? clock.UtcNow.AddSeconds(options.Value.CommandTimeoutSeconds),
            payload.RootElement.Clone());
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
            row.Status == GatewayAgentStatuses.Active
            && row.LastSeenAt is { } seen
            && seen >= offlineAfter,
            row.LastError,
            row.EnrolledAt,
            row.RevokedAt);

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    private static string? TrimError(string? value, bool succeeded)
        => succeeded ? null : Trim(value ?? "代理执行失败。", 2000);

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max];
}
