using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 按来源应用部署写入网关部署与凭据。名称与 Admin URL 冲突时跳过本次写入，
/// 不接管手工创建的网关；凭据按指纹判断是否需要轮换。
/// </summary>
public sealed class GatewayAppRegistryWriter(
    CardoDbContext db,
    DeploymentCredentialProtector protector,
    AuditEventWriter audit,
    IClock clock,
    ILogger<GatewayAppRegistryWriter> logger)
{
    public async Task UpsertAsync(
        GatewayDeployment? existing,
        AppGatewayRuntime runtime,
        CancellationToken cancellationToken)
    {
        var target = GatewayAppTargetFactory.TryBuild(runtime, logger);
        if (target is null)
        {
            return;
        }

        if (await GatewayAppRegistryNaming.AdminUrlTakenAsync(db, target.AdminUrl, existing?.Id, cancellationToken))
        {
            logger.LogWarning(
                "Admin URL {AdminUrl} 已被其他网关使用，跳过应用部署 {DeploymentId} 的自动登记。",
                target.AdminUrl,
                runtime.AppDeploymentId);
            return;
        }

        var name = await GatewayAppRegistryNaming.ResolveNameAsync(db, existing?.Id, runtime, cancellationToken);
        if (name is null)
        {
            logger.LogWarning("无法为应用部署 {DeploymentId} 生成唯一网关名称，跳过自动登记。", runtime.AppDeploymentId);
            return;
        }

        if (existing is null)
        {
            await CreateAsync(runtime, target, name, cancellationToken);
        }
        else
        {
            await UpdateAsync(existing, runtime, target, name, cancellationToken);
        }
    }

    private async Task CreateAsync(
        AppGatewayRuntime runtime,
        GatewayTarget target,
        string name,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var deployment = new GatewayDeployment
        {
            Id = Guid.CreateVersion7(),
            HostNodeId = runtime.NodeId,
            SourceAppDeploymentId = runtime.AppDeploymentId,
            Name = name,
            Kind = GatewayKinds.Managed,
            AdminUrl = target.AdminUrl,
            DataPlaneUrl = target.DataPlaneUrl,
            RegionLabel = target.RegionLabel,
            Longitude = target.Longitude,
            Latitude = target.Latitude,
            LastHealthStatus = DeploymentHealthStatuses.Unknown,
            SortOrder = 0,
            CreatedAt = now,
            UpdatedAt = now,
        };

        deployment.Credential = new DeploymentCredential
        {
            DeploymentId = deployment.Id,
            AdminKeyCiphertext = protector.Protect(target.AdminKey),
            ViewerKeyCiphertext = protector.Protect(target.ViewerKey),
            AdminKeyFingerprint = DeploymentCredentialProtector.Fingerprint(target.AdminKey),
            ViewerKeyFingerprint = DeploymentCredentialProtector.Fingerprint(target.ViewerKey),
            CreatedAt = now,
            UpdatedAt = now,
        };

        await EnsureAppStoreInstanceAsync(deployment, target, now, cancellationToken);

        db.GatewayDeployments.Add(deployment);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            logger.LogWarning(
                ex,
                "应用部署 {DeploymentId} 的网关登记与现有名称或 Admin URL 冲突，跳过。",
                runtime.AppDeploymentId);
            db.ChangeTracker.Clear();
            return;
        }

        await audit.WriteAsync(
            "gateway.app_deployment.registered",
            null,
            "system",
            "gateway_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                source_app_deployment_id = runtime.AppDeploymentId,
                name,
                admin_url = target.AdminUrl,
            }),
            null,
            cancellationToken,
            actorType: "system");
    }

    private async Task UpdateAsync(
        GatewayDeployment deployment,
        AppGatewayRuntime runtime,
        GatewayTarget target,
        string name,
        CancellationToken cancellationToken)
    {
        var changed = false;

        if (deployment.HostNodeId != runtime.NodeId)
        {
            deployment.HostNodeId = runtime.NodeId;
            changed = true;
        }

        if (deployment.Name != name)
        {
            deployment.Name = name;
            changed = true;
        }

        if (deployment.Kind != GatewayKinds.Managed)
        {
            deployment.Kind = GatewayKinds.Managed;
            changed = true;
        }

        if (deployment.AdminUrl != target.AdminUrl)
        {
            deployment.AdminUrl = target.AdminUrl;
            changed = true;
        }

        if (deployment.DataPlaneUrl != target.DataPlaneUrl)
        {
            deployment.DataPlaneUrl = target.DataPlaneUrl;
            changed = true;
        }

        if (deployment.RegionLabel != target.RegionLabel)
        {
            deployment.RegionLabel = target.RegionLabel;
            changed = true;
        }

        if (deployment.Longitude != target.Longitude)
        {
            deployment.Longitude = target.Longitude;
            changed = true;
        }

        if (deployment.Latitude != target.Latitude)
        {
            deployment.Latitude = target.Latitude;
            changed = true;
        }

        // 应用恢复运行后清除停止标记，实际可达性由健康探测刷新。
        if (deployment.LastHealthError == GatewayAppRegistrationService.SourceStoppedError)
        {
            deployment.LastHealthStatus = DeploymentHealthStatuses.Unknown;
            deployment.LastHealthError = null;
            changed = true;
        }

        var now = clock.UtcNow;
        if (UpdateCredential(deployment, target, now))
        {
            changed = true;
        }

        if (await EnsureAppStoreInstanceAsync(deployment, target, now, cancellationToken))
        {
            changed = true;
        }

        if (!changed)
        {
            return;
        }

        deployment.UpdatedAt = now;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            logger.LogWarning(
                ex,
                "应用部署 {DeploymentId} 的网关更新与现有名称或 Admin URL 冲突，跳过。",
                runtime.AppDeploymentId);
            db.ChangeTracker.Clear();
            return;
        }

        await audit.WriteAsync(
            "gateway.app_deployment.updated",
            null,
            "system",
            "gateway_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                source_app_deployment_id = runtime.AppDeploymentId,
                name = deployment.Name,
                admin_url = deployment.AdminUrl,
            }),
            null,
            cancellationToken,
            actorType: "system");
    }

    /// <summary>按指纹判断 key 是否变化；仅变化时轮换密文并保留上一版指纹。</summary>
    private bool UpdateCredential(
        GatewayDeployment deployment,
        GatewayTarget target,
        DateTimeOffset now)
    {
        var credential = deployment.Credential;
        if (credential is null)
        {
            credential = new DeploymentCredential
            {
                DeploymentId = deployment.Id,
                AdminKeyCiphertext = protector.Protect(target.AdminKey),
                ViewerKeyCiphertext = protector.Protect(target.ViewerKey),
                AdminKeyFingerprint = DeploymentCredentialProtector.Fingerprint(target.AdminKey),
                ViewerKeyFingerprint = DeploymentCredentialProtector.Fingerprint(target.ViewerKey),
                CreatedAt = now,
                UpdatedAt = now,
            };
            deployment.Credential = credential;
            db.DeploymentCredentials.Add(credential);
            return true;
        }

        var changed = false;
        var adminFingerprint = DeploymentCredentialProtector.Fingerprint(target.AdminKey);

        if (credential.AdminKeyFingerprint != adminFingerprint)
        {
            credential.PreviousAdminKeyFingerprint = credential.AdminKeyFingerprint;
            credential.AdminKeyCiphertext = protector.Protect(target.AdminKey);
            credential.AdminKeyFingerprint = adminFingerprint;
            credential.RotatedAt = now;
            changed = true;
        }

        var viewerFingerprint = DeploymentCredentialProtector.Fingerprint(target.ViewerKey);

        if (credential.ViewerKeyFingerprint != viewerFingerprint)
        {
            credential.PreviousViewerKeyFingerprint = credential.ViewerKeyFingerprint;
            credential.ViewerKeyCiphertext = protector.Protect(target.ViewerKey);
            credential.ViewerKeyFingerprint = viewerFingerprint;
            credential.RotatedAt = now;
            changed = true;
        }

        if (changed)
        {
            credential.UpdatedAt = now;
        }

        return changed;
    }

    /// <summary>
    /// 应用商店网关固定对应一个 default 实例；登记时同步 admin/data 端点。
    /// 后续指标/Agent 绑定都挂在这个实例上，不再只写部署级 AdminUrl。
    /// </summary>
    private async Task<bool> EnsureAppStoreInstanceAsync(
        GatewayDeployment deployment,
        GatewayTarget target,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var instance = await db.GatewayInstances
            .Include(x => x.Endpoints)
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deployment.Id
                     && x.DeletedAt == null
                     && (x.Name == "default" || x.Role == GatewayInstanceRoles.Primary),
                cancellationToken);

        var changed = false;

        if (instance is null)
        {
            instance = new GatewayInstance
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deployment.Id,
                Name = "default",
                Role = GatewayInstanceRoles.Primary,
                Enabled = true,
                AgentMode = GatewayAgentModes.None,
                HostNodeId = deployment.HostNodeId,
                ObservedPortMappings = "[]",
                RuntimeLimits = "{}",
                LastHealthStatus = DeploymentHealthStatuses.Unknown,
                CreatedAt = now,
                UpdatedAt = now,
            };

            db.GatewayInstances.Add(instance);
            changed = true;
        }
        else if (instance.HostNodeId != deployment.HostNodeId)
        {
            instance.HostNodeId = deployment.HostNodeId;
            instance.UpdatedAt = now;
            changed = true;
        }

        if (SyncEndpoint(
                instance,
                GatewayEndpointRoles.Admin,
                target.AdminUrl,
                GatewayEndpointScopes.Internal,
                now))
        {
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(target.DataPlaneUrl)
            && Uri.TryCreate(target.DataPlaneUrl, UriKind.Absolute, out var dataUri))
        {
            var dataRole = dataUri.Scheme == Uri.UriSchemeHttps
                ? GatewayEndpointRoles.Https
                : GatewayEndpointRoles.Http;

            if (SyncEndpoint(
                    instance,
                    dataRole,
                    target.DataPlaneUrl,
                    GatewayEndpointScopes.Public,
                    now))
            {
                changed = true;
            }
        }

        return changed;
    }

    private static bool SyncEndpoint(
        GatewayInstance instance,
        string role,
        string? url,
        string scope,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return false;
        }

        var scheme = uri.Scheme.ToLowerInvariant();
        var path = uri.AbsolutePath is "" or "/" ? string.Empty : uri.AbsolutePath;
        var isDataEndpoint = role is GatewayEndpointRoles.Http or GatewayEndpointRoles.Https;

        var existing = instance.Endpoints.FirstOrDefault(x =>
            x.DeletedAt == null
            && (isDataEndpoint
                ? x.Role is GatewayEndpointRoles.Http or GatewayEndpointRoles.Https
                : x.Role == role));

        if (existing is null)
        {
            instance.Endpoints.Add(new GatewayEndpoint
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = instance.DeploymentId,
                InstanceId = instance.Id,
                Role = role,
                Scheme = scheme,
                Host = uri.Host,
                Port = uri.Port,
                Path = path,
                Scope = scope,
                Source = GatewayEndpointSources.Declared,
                TlsVerify = true,
                Enabled = true,
                CreatedAt = now,
                UpdatedAt = now,
            });

            return true;
        }

        if (existing.Role == role
            && existing.Scheme == scheme
            && existing.Host == uri.Host
            && existing.Port == uri.Port
            && existing.Path == path)
        {
            return false;
        }

        existing.Role = role;
        existing.Scheme = scheme;
        existing.Host = uri.Host;
        existing.Port = uri.Port;
        existing.Path = path;
        existing.Scope = scope;
        existing.UpdatedAt = now;
        return true;
    }
}