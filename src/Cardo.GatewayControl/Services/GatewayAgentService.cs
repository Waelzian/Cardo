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

/// <summary>
/// 代理入网、心跳、命令与证书续期。入网必须通过运行时预检并绑定到唯一实例；
/// 心跳只把运行时快照写回自己绑定的实例。
/// </summary>
public sealed partial class GatewayAgentService(
    CardoDbContext db,
    GatewayAgentCertificateService certificates,
    GatewaySecretProtector protector,
    AuditEventWriter audit,
    GatewayAgentSessionHub sessions,
    IOptions<GatewayAgentOptions> options,
    IClock clock)
{
    public async Task<AgentEnrollmentTokenResponse> CreateEnrollmentTokenAsync(
        Guid deploymentId,
        Guid? instanceId,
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

        if (instanceId is { } target)
        {
            var instance = await db.GatewayInstances
                               .AsNoTracking()
                               .FirstOrDefaultAsync(
                                   x => x.Id == target
                                        && x.DeploymentId == deploymentId
                                        && x.DeletedAt == null,
                                   cancellationToken)
                           ?? throw BusinessErrorException.NotFound("网关实例");

            if (await db.GatewayAgents.AnyAsync(
                    x => x.InstanceId == target && x.Status != GatewayAgentStatuses.Revoked,
                    cancellationToken))
            {
                throw BusinessErrorException.Conflict(
                    "gateway_instance_already_bound",
                    $"实例 {instance.Name} 已绑定代理。");
            }
        }

        await certificates.EnsureCaAsync(cancellationToken);

        var token = GatewayAgentCertificateService.GenerateToken();
        var now = clock.UtcNow;
        var expiresAt = now.AddMinutes(15);

        db.GatewayAgentEnrollmentTokens.Add(new GatewayAgentEnrollmentToken
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            InstanceId = instanceId,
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
            JsonSerializer.Serialize(new { expiresAt, instanceId }),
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
                      .AsNoTracking()
                      .FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken)
                  ?? throw BusinessErrorException.Invalid("agent_token_invalid", "入网 token 无效。");

        if (row.UsedAt is not null || row.ExpiresAt <= now)
        {
            throw BusinessErrorException.Invalid("agent_token_invalid", "入网 token 已使用或已过期。");
        }

        if (row.InstanceId is { } boundInstanceId
            && request.InstanceId is { } requestedInstanceId
            && requestedInstanceId != boundInstanceId)
        {
            throw BusinessErrorException.Invalid(
                "agent_instance_invalid",
                "入网请求中的实例与 token 绑定实例不一致。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await GatewayLocking.LockConfigurationAndDeploymentAsync(db, row.DeploymentId, cancellationToken);

        var consumedAt = clock.UtcNow;
        var consumed = await db.GatewayAgentEnrollmentTokens
            .Where(x => x.Id == row.Id
                        && x.UsedAt == null
                        && x.ExpiresAt > consumedAt)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.UsedAt, (DateTimeOffset?)consumedAt),
                cancellationToken);

        if (consumed == 0)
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
                x => x.DeploymentId == deployment.Id
                     && x.Status != GatewayAgentStatuses.Revoked
                     && x.Name == name,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("agent_name_conflict", $"代理名称 {name} 已存在。");
        }

        var manifest = EnsureRuntimeAvailable(request);

        var instance = await ResolveInstanceAsync(
            deployment,
            name,
            row.InstanceId ?? request.InstanceId,
            consumedAt,
            cancellationToken);

        var agent = new GatewayAgent
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            InstanceId = instance.Id,
            Name = name,
            Status = GatewayAgentStatuses.Pending,
            AgentVersion = Trim(request.AgentVersion, 50),
            Os = Trim(request.Os, 50),
            Arch = Trim(request.Arch, 50),
            EnrolledAt = consumedAt,
            CreatedAt = consumedAt,
            UpdatedAt = consumedAt,
        };

        var signed = await certificates.SignAsync(agent.Id, request.CsrPem, cancellationToken);
        agent.CertificateSerial = signed.Serial;
        agent.CertificateExpiresAt = signed.ExpiresAt;

        instance.AgentMode = GatewayAgentModes.External;
        instance.RuntimeProvider = FirstAvailableKind(manifest) ?? instance.RuntimeProvider;
        instance.UpdatedAt = consumedAt;

        db.GatewayAgents.Add(agent);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("agent_name_conflict", $"代理名称 {name} 已存在或实例已绑定其他代理。");
        }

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
                instanceId = instance.Id,
                runtime = instance.RuntimeProvider,
            }),
            null,
            cancellationToken);

        return new AgentEnrollmentResponse(
            agent.Id,
            deployment.Id,
            signed.CertificatePem,
            await certificates.GetCaPemAsync(cancellationToken),
            options.Value.HeartbeatSeconds,
            instance.Id,
            instance.StreamPortRangeStart,
            instance.StreamPortRangeEnd,
            instance.RuntimeProvider);
    }

    private static string? FirstAvailableKind(GatewayRuntimeManifest manifest)
        => manifest.Runtimes.FirstOrDefault(x => x.Available)?.Kind;

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
