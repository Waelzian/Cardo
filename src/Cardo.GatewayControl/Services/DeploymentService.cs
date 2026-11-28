using System.Security.Cryptography;
using System.Text;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 网关部署：配置与发布单位。部署拥有自己的业务模型与发布历史；
/// 删除为软删除，要求没有进行中的发布或租约。
/// </summary>
public sealed class DeploymentService(
    CardoDbContext db,
    DeploymentCredentialProtector protector,
    DeploymentCredentialStore credentialStore,
    IGatewayDataPlane apisix,
    PluginCatalogService pluginCatalog,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<DeploymentSummary>> ListAsync(
        Guid? environmentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        var page = query.NormalizedPage;
        var pageSize = query.NormalizedPageSize;
        var search = query.NormalizedSearch;

        var source = db.GatewayDeployments
            .Include(x => x.Environment)
            .Include(x => x.Credential)
            .Where(x => x.DeletedAt == null);

        if (environmentId is { } envId)
        {
            source = source.Where(x => x.EnvironmentId == envId);
        }

        if (search is not null)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%")
                                       || EF.Functions.ILike(x.AdminUrl, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var deployments = await source
            .OrderBy(x => x.Environment!.SortOrder)
            .ThenBy(x => x.SortOrder)
            .ThenBy(x => x.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var ids = deployments.Select(x => x.Id).ToList();
        var counts = await GetCountsAsync(ids, cancellationToken);

        return new PagedResponse<DeploymentSummary>(
            deployments.Select(x => ToSummary(db, x, counts.GetValueOrDefault(x.Id) ?? EmptyCounts)).ToList(),
            total);
    }

    public async Task<DeploymentDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var deployment = await FindAsync(id, cancellationToken);
        var counts = await GetCountsAsync([id], cancellationToken);
        var destinationCount = await db.GatewayDestinations
            .CountAsync(x => db.GatewayUpstreamClusters
                .Any(c => c.Id == x.ClusterId && c.DeploymentId == id), cancellationToken);
        var latestSnapshotVersion = await db.ConfigSnapshots
            .Where(x => x.DeploymentId == id)
            .MaxAsync(x => (long?)x.Version, cancellationToken);
        var latestReleaseStatus = await db.GatewayReleases
            .Where(x => x.DeploymentId == id)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => x.Status)
            .FirstOrDefaultAsync(cancellationToken);

        return new DeploymentDetail(
            ToSummary(db, deployment, counts.GetValueOrDefault(id) ?? EmptyCounts),
            destinationCount,
            latestSnapshotVersion,
            latestReleaseStatus);
    }

    public async Task<DeploymentSummary> CreateAsync(
        Guid environmentId,
        CreateDeploymentRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var environment = await db.ControlEnvironments
            .FirstOrDefaultAsync(x => x.Id == environmentId && x.DeletedAt == null, cancellationToken)
            ?? throw BusinessErrorException.NotFound("环境");

        var name = GatewayValidation.RequiredText(request.Name, 100, "部署名称");
        var adminUrl = GatewayValidation.NormalizeAdminUrl(request.AdminUrl);
        var dataPlaneUrl = GatewayValidation.NormalizeDataPlaneUrl(request.DataPlaneUrl);
        var adminKey = GatewayValidation.RequiredKey(request.AdminKey, "Admin key");
        var viewerKey = GatewayValidation.RequiredKey(request.ViewerKey, "Viewer key");

        await EnsureNameAvailableAsync(environmentId, null, name, cancellationToken);
        await EnsureAdminUrlAvailableAsync(null, adminUrl, cancellationToken);

        var now = clock.UtcNow;
        var deployment = new GatewayDeployment
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = environment.Id,
            Name = name,
            AdminUrl = adminUrl,
            DataPlaneUrl = dataPlaneUrl,
            LastHealthStatus = DeploymentHealthStatuses.Unknown,
            SortOrder = request.SortOrder,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        deployment.Credential = new DeploymentCredential
        {
            DeploymentId = deployment.Id,
            AdminKeyCiphertext = protector.Protect(adminKey),
            ViewerKeyCiphertext = protector.Protect(viewerKey),
            AdminKeyFingerprint = DeploymentCredentialProtector.Fingerprint(adminKey),
            ViewerKeyFingerprint = DeploymentCredentialProtector.Fingerprint(viewerKey),
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.GatewayDeployments.Add(deployment);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out var constraint))
        {
            throw constraint switch
            {
                not null when constraint.Contains("admin_url", StringComparison.Ordinal) =>
                    BusinessErrorException.Conflict("duplicate_admin_url", "该 Admin URL 已被其他部署使用。"),
                _ => BusinessErrorException.Conflict("duplicate_deployment", "该环境下已存在同名部署。"),
            };
        }

        await WriteAuditAsync("gateway.deployment.created", deployment.Id, actor, cancellationToken);
        return (await GetAsync(deployment.Id, cancellationToken)).Summary;
    }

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

        await EnsureNameAvailableAsync(deployment.EnvironmentId, id, name, cancellationToken);
        await EnsureAdminUrlAvailableAsync(id, adminUrl, cancellationToken);
        await EnsureAdminUrlChangeAllowedAsync(deployment, adminUrl, cancellationToken);

        RowVersion.Apply(db, deployment, request.Version);
        deployment.Name = name;
        deployment.AdminUrl = adminUrl;
        deployment.DataPlaneUrl = dataPlaneUrl;
        deployment.SortOrder = request.SortOrder;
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
            var connection = new ApisixConnection(deployment.AdminUrl, adminKey, viewerKey);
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

    public async Task<DeploymentProbeResponse> ProbeAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var deployment = await FindAsync(id, cancellationToken);
        var keys = await credentialStore.FindAsync(id, cancellationToken)
                   ?? throw BusinessErrorException.Conflict(
                       "credential_missing",
                       "该部署尚未配置可用的 Admin/Viewer 凭据。");

        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
        var admin = await apisix.ProbeAsync(connection, DataPlaneKey.Admin, cancellationToken);
        var viewerOk = false;
        var pluginCount = 0;
        string? pluginError = null;
        string? catalogWarning = null;

        var streamSupported = deployment.StreamSupported;
        string? streamError = null;
        string? catalogHash = deployment.PluginCatalogHash;
        var streamPluginCount = 0;

        if (admin.Reachable)
        {
            var viewer = await apisix.ValidateKeyAsync(connection, DataPlaneKey.Viewer, cancellationToken);
            viewerOk = viewer.Ok;

            if (viewer.Ok)
            {
                try
                {
                    var sync = await pluginCatalog.SyncAsync(
                        deployment,
                        connection,
                        cancellationToken,
                        admin.Version ?? deployment.ApisixVersion);
                    pluginCount = sync.HttpCount;
                    streamPluginCount = sync.StreamCount;
                    streamSupported = sync.StreamSupported;
                    streamError = sync.StreamError;
                    catalogHash = sync.Hash;
                    catalogWarning = sync.Warning;
                }
                catch (Exception ex) when (ex is ApisixException or HttpRequestException)
                {
                    pluginError = "读取插件清单失败。";
                }
            }
        }

        var status = admin.Reachable
            ? (viewerOk ? DeploymentHealthStatuses.Healthy : DeploymentHealthStatuses.Unauthorized)
            : admin.ErrorKind == ApisixProbeErrorKind.Unauthorized
                ? DeploymentHealthStatuses.Unauthorized
                : DeploymentHealthStatuses.Unreachable;

        var now = clock.UtcNow;
        var healthError = status == DeploymentHealthStatuses.Healthy
            ? null
            : pluginError ?? admin.Error ?? "Viewer key 校验失败。";
        var version = string.IsNullOrWhiteSpace(admin.Version)
            ? deployment.ApisixVersion
            : admin.Version;

        // 探测与健康轮询都写部署元数据；用 ExecuteUpdate 避免 xmin 并发令牌互相打断。
        await db.GatewayDeployments
            .Where(x => x.Id == deployment.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, status)
                    .SetProperty(x => x.LastHealthLatencyMs, (int)Math.Min(admin.LatencyMs, int.MaxValue))
                    .SetProperty(x => x.LastHealthError, healthError)
                    .SetProperty(x => x.LastHealthAt, now)
                    .SetProperty(x => x.UpdatedAt, now)
                    .SetProperty(x => x.ApisixVersion, version),
                cancellationToken);

        return new DeploymentProbeResponse(
            status,
            admin.StatusCode,
            admin.LatencyMs,
            version,
            admin.Reachable,
            viewerOk,
            pluginCount,
            streamPluginCount,
            streamSupported,
            streamError,
            catalogHash,
            deployment.LastHealthError,
            now,
            catalogWarning);
    }

    internal async Task<GatewayDeployment> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayDeployments
               .Include(x => x.Environment)
               .Include(x => x.Credential)
               .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

    internal async Task<GatewayDeployment> FindInEnvironmentAsync(
        Guid environmentId,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await FindAsync(deploymentId, cancellationToken);

        if (deployment.EnvironmentId != environmentId)
        {
            throw BusinessErrorException.NotFound("网关部署");
        }

        return deployment;
    }

    private async Task<Dictionary<Guid, DeploymentCounts>> GetCountsAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var applications = await db.GatewayApplications
            .Where(x => ids.Contains(x.DeploymentId))
            .GroupBy(x => x.DeploymentId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        var routes = await db.GatewayRoutes
            .Where(x => ids.Contains(x.DeploymentId))
            .GroupBy(x => x.DeploymentId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        var clusters = await db.GatewayUpstreamClusters
            .Where(x => ids.Contains(x.DeploymentId))
            .GroupBy(x => x.DeploymentId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        return ids.ToDictionary(
            x => x,
            x => new DeploymentCounts(
                applications.GetValueOrDefault(x),
                routes.GetValueOrDefault(x),
                clusters.GetValueOrDefault(x)));
    }

    private static DeploymentSummary ToSummary(
        CardoDbContext db,
        GatewayDeployment deployment,
        DeploymentCounts counts)
        => new(
            deployment.Id,
            deployment.EnvironmentId,
            deployment.Environment?.Name ?? string.Empty,
            deployment.Name,
            deployment.AdminUrl,
            deployment.DataPlaneUrl,
            deployment.ApisixVersion,
            deployment.PluginInventoryHash,
            deployment.PluginCatalogHash,
            deployment.PluginCatalogUpdatedAt,
            deployment.StreamSupported,
            deployment.StreamProbeError,
            deployment.StreamProbedAt,
            deployment.IdentityMode,
            deployment.UnsafePluginsEnabled,
            deployment.NativeResourcesEnabled,
            deployment.PluginInstallationsEnabled,
            deployment.LastHealthStatus,
            deployment.LastHealthLatencyMs,
            deployment.LastHealthError,
            deployment.LastHealthAt,
            deployment.TargetReleaseId,
            deployment.AppliedReleaseId,
            deployment.SortOrder,
            counts.Applications,
            counts.Routes,
            counts.Clusters,
            deployment.Credential is { } credential
                ? new CredentialSummary(
                    credential.AdminKeyFingerprint,
                    credential.ViewerKeyFingerprint,
                    credential.UpdatedAt)
                : null,
            deployment.CreatedAt,
            deployment.UpdatedAt,
            RowVersion.Read(db, deployment));

    private async Task EnsureNameAvailableAsync(
        Guid environmentId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayDeployments.AnyAsync(
            x => x.EnvironmentId == environmentId
                 && x.DeletedAt == null
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_deployment", "该环境下已存在同名部署。");
        }
    }

    private async Task EnsureAdminUrlChangeAllowedAsync(
        GatewayDeployment deployment,
        string adminUrl,
        CancellationToken cancellationToken)
    {
        if (string.Equals(deployment.AdminUrl, adminUrl, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // 有发布历史或已收敛状态的部署换 Admin URL 会在旧 APISIX 留下永久残留；
        // 必须先下线或改为新建部署。
        var hasHistory = deployment.AppliedReleaseId is not null
                         || await db.GatewayReleases.AnyAsync(
                             x => x.DeploymentId == deployment.Id,
                             cancellationToken)
                         || await db.ObservedResources.AnyAsync(
                             x => x.DeploymentId == deployment.Id,
                             cancellationToken);

        if (hasHistory)
        {
            throw BusinessErrorException.Conflict(
                "admin_url_locked",
                "该部署已有发布或观测记录，不能直接修改 Admin URL；请先下线，或新建部署。");
        }
    }

    private async Task EnsureAdminUrlAvailableAsync(
        Guid? excludeId,
        string adminUrl,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayDeployments.AnyAsync(
            x => x.AdminUrl == adminUrl
                 && x.DeletedAt == null
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_admin_url", "该 Admin URL 已被其他部署使用。");
        }
    }

    private static string HashPlugins(IReadOnlyList<string> plugins)
    {
        var text = string.Join('\n', plugins.OrderBy(x => x, StringComparer.Ordinal));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_deployment",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);

    private sealed record DeploymentCounts(int Applications, int Routes, int Clusters);

    private static readonly DeploymentCounts EmptyCounts = new(0, 0, 0);
}
