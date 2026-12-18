using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class DeploymentService
{
    public async Task<DeploymentSummary> UpdateAsync(
        Guid id,
        UpdateDeploymentRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await FindAsync(id, cancellationToken);
        var name = GatewayValidation.RequiredText(request.Name, 100, "部署名称");
        var adminUrl = GatewayValidation.NormalizeAdminUrl(request.AdminUrl);
        var dataPlaneUrl = GatewayValidation.NormalizeDataPlaneUrl(request.DataPlaneUrl);
        var (regionLabel, longitude, latitude) = NormalizeMapCoordinates(
            request.RegionLabel,
            request.Longitude,
            request.Latitude);

        await EnsureNameAvailableAsync(id, name, cancellationToken);
        await EnsureAdminUrlAvailableAsync(id, adminUrl, cancellationToken);
        await EnsureAdminUrlChangeAllowedAsync(deployment, adminUrl, cancellationToken);

        RowVersion.Apply(db, deployment, request.Version);

        var adminUrlChanged = !string.Equals(deployment.AdminUrl, adminUrl, StringComparison.OrdinalIgnoreCase);
        var dataPlaneUrlChanged = !string.Equals(deployment.DataPlaneUrl, dataPlaneUrl, StringComparison.OrdinalIgnoreCase);

        deployment.Name = name;
        deployment.AdminUrl = adminUrl;
        deployment.DataPlaneUrl = dataPlaneUrl;
        deployment.RegionLabel = regionLabel;
        deployment.Longitude = longitude;
        deployment.Latitude = latitude;
        deployment.SortOrder = request.SortOrder;

        if (adminUrlChanged || dataPlaneUrlChanged)
        {
            await SyncDeploymentEndpointsAsync(
                deployment,
                adminUrl,
                dataPlaneUrl,
                cancellationToken);
        }

        // ClearHostNode 显式解绑；否则省略 HostNodeId 表示保持原关联，传入才改绑定。
        if (request.ClearHostNode)
        {
            deployment.HostNodeId = null;
        }
        else if (request.HostNodeId is { } hostNodeId)
        {
            deployment.HostNodeId = await RequireHostNodeAsync(hostNodeId, cancellationToken);
        }

        if (request.AutoReconcileEnabled is { } autoReconcile)
        {
            if (autoReconcile && deployment.Kind != GatewayKinds.Managed)
            {
                throw BusinessErrorException.ConflictWithDetails(
                    "capability_not_supported",
                    "外部网关不执行自动收敛；请由运营方处理。",
                    new Dictionary<string, object?>
                    {
                        ["operation"] = "auto_reconcile",
                        ["kind"] = deployment.Kind,
                    });
            }

            deployment.AutoReconcileEnabled = autoReconcile;
        }

        if (request.AutoReconcileCooldownMinutes is { } cooldown)
        {
            if (cooldown is < 1 or > 1440)
            {
                throw BusinessErrorException.Invalid(
                    "invalid_cooldown",
                    "自动收敛冷却时间必须在 1–1440 分钟之间。");
            }

            deployment.AutoReconcileCooldownMinutes = cooldown;
        }

        deployment.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_deployment", "部署名称或 Admin URL 已被使用。");
        }

        await WriteAuditAsync("gateway.deployment.updated", deployment.Id, actor, cancellationToken);
        return (await GetAsync(id, cancellationToken)).Summary;
    }

    public async Task<CredentialRotationResponse> UpdateCredentialsAsync(
        Guid id,
        UpdateCredentialsRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await FindAsync(id, cancellationToken);
        var adminKey = GatewayValidation.RequiredKey(request.AdminKey, "Admin key");
        var viewerKey = GatewayValidation.RequiredKey(request.ViewerKey, "Viewer key");
        var now = clock.UtcNow;
        var verify = request.Verify ?? true;
        var adminValid = true;
        var viewerValid = true;

        if (verify)
        {
            var connection = new ApisixConnection(
                await adminEndpoints.ResolveAsync(deployment, cancellationToken),
                adminKey,
                viewerKey);
            var adminProbe = await apisix.ProbeAsync(connection, DataPlaneKey.Admin, cancellationToken);
            var viewerProbe = await apisix.ValidateKeyAsync(connection, DataPlaneKey.Viewer, cancellationToken);
            adminValid = adminProbe.Reachable;
            viewerValid = viewerProbe.Ok;

            if (!adminValid || !viewerValid)
            {
                throw BusinessErrorException.Conflict(
                    "credential_unverified",
                    !adminValid
                        ? "新 Admin key 无法访问 Admin API，未保存。"
                        : "新 Viewer key 无法读取 Admin API，未保存。");
            }
        }

        var credential = deployment.Credential;
        var previousAdmin = credential?.AdminKeyFingerprint;
        var previousViewer = credential?.ViewerKeyFingerprint;

        if (credential is null)
        {
            credential = new DeploymentCredential
            {
                DeploymentId = deployment.Id,
                CreatedAt = now,
            };
            db.DeploymentCredentials.Add(credential);
        }

        credential.AdminKeyCiphertext = protector.Protect(adminKey);
        credential.ViewerKeyCiphertext = protector.Protect(viewerKey);
        credential.AdminKeyFingerprint = DeploymentCredentialProtector.Fingerprint(adminKey);
        credential.ViewerKeyFingerprint = DeploymentCredentialProtector.Fingerprint(viewerKey);
        credential.PreviousAdminKeyFingerprint = previousAdmin;
        credential.PreviousViewerKeyFingerprint = previousViewer;
        credential.RotatedAt = now;
        credential.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        // 只记录指纹；明文 key 不进入审计。
        await audit.WriteAsync(
            "gateway.deployment.credentials.rotated",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deployment.Id.ToString(),
            System.Text.Json.JsonSerializer.Serialize(new
            {
                admin_before = previousAdmin,
                admin_after = credential.AdminKeyFingerprint,
                viewer_before = previousViewer,
                viewer_after = credential.ViewerKeyFingerprint,
                verified = verify,
            }),
            actor.IpAddress,
            cancellationToken);

        return new CredentialRotationResponse(
            new CredentialSummary(
                credential.AdminKeyFingerprint,
                credential.ViewerKeyFingerprint,
                credential.UpdatedAt),
            adminValid,
            viewerValid,
            PendingActivation: !verify,
            credential.RotatedAt);
    }

    internal async Task<GatewayDeployment> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
               .Include(x => x.HostNode)
               .Include(x => x.Credential)
               .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

        if (envContext.IsResolved
            && !envContext.IsPlatformAdmin
            && !await db.GatewayEnvironmentGrants.AnyAsync(
                g => g.DeploymentId == id && g.EnvironmentId == envContext.EnvironmentId,
                cancellationToken))
        {
            throw BusinessErrorException.Forbidden(
                "gateway_grant_required",
                "当前环境未被授权访问该物理网关。");
        }

        return deployment;
    }
}
