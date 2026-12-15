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
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 网关部署：配置与发布单位。部署拥有自己的业务模型与发布历史；
/// 删除为软删除，要求没有进行中的发布或租约。
/// </summary>
public sealed partial class DeploymentService(
    CardoDbContext db,
    DeploymentCredentialProtector protector,
    IGatewayDataPlane apisix,
    IOptions<CardoAuthOptions> cardoAuthOptions,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<DeploymentSummary>> ListAsync(
        PageQuery query,
        CancellationToken cancellationToken)
    {
        var page = query.NormalizedPage;
        var pageSize = query.NormalizedPageSize;
        var search = query.NormalizedSearch;

        var source = db.GatewayDeployments
            .Include(x => x.HostNode)
            .Include(x => x.Credential)
            .Where(x => x.DeletedAt == null);

        if (search is not null)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%")
                                       || EF.Functions.ILike(x.AdminUrl, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var deployments = await source
            .OrderBy(x => x.SortOrder)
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

    /// <summary>按来源应用部署查找自动注册的网关；不存在时返回 404。</summary>
    public async Task<DeploymentSummary> GetBySourceAppAsync(
        Guid appDeploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .Include(x => x.HostNode)
                             .Include(x => x.Credential)
                             .FirstOrDefaultAsync(
                                 x => x.SourceAppDeploymentId == appDeploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var counts = await GetCountsAsync([deployment.Id], cancellationToken);
        return ToSummary(db, deployment, counts.GetValueOrDefault(deployment.Id) ?? EmptyCounts);
    }

    /// <summary>新建网关部署；部署是配置与发布的唯一分组单位。</summary>
    public async Task<DeploymentSummary> CreateAsync(
        CreateDeploymentRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.RequiredText(request.Name, 100, "部署名称");
        var adminUrl = GatewayValidation.NormalizeAdminUrl(request.AdminUrl);
        var dataPlaneUrl = GatewayValidation.NormalizeDataPlaneUrl(request.DataPlaneUrl);
        var adminKey = GatewayValidation.RequiredKey(request.AdminKey, "Admin key");
        var viewerKey = GatewayValidation.RequiredKey(request.ViewerKey, "Viewer key");
        var kind = GatewayRegistryRules.RequireKind(request.Kind);
        var identityMode = NormalizeIdentityMode(request.IdentityMode);
        var initialInput = request.InitialInstance;
        if (initialInput is not null)
        {
            ValidateInitialInstance(initialInput, adminUrl, dataPlaneUrl, clock.UtcNow);
        }

        var hostNodeId = await RequireHostNodeAsync(request.HostNodeId, cancellationToken);
        var certificatePush = request.CertificatePushEnabled
                              ?? GatewayRegistryRules.DefaultCertificatePush(kind);
        var cardoAuthVersion = GatewayRegistryRules.NormalizeCardoAuthVersion(request.CardoAuthVersion)
                               ?? GatewayRegistryRules.DefaultCardoAuthVersion(kind, cardoAuthOptions.Value);
        var (regionLabel, longitude, latitude) = NormalizeMapCoordinates(
            request.RegionLabel,
            request.Longitude,
            request.Latitude);

        await EnsureNameAvailableAsync(null, name, cancellationToken);
        await EnsureAdminUrlAvailableAsync(null, adminUrl, cancellationToken);

        var now = clock.UtcNow;
        var deployment = new GatewayDeployment
        {
            Id = Guid.CreateVersion7(),
            HostNodeId = hostNodeId,
            Name = name,
            Kind = kind,
            IdentityMode = identityMode,
            CertificatePushEnabled = certificatePush,
            CardoAuthVersion = cardoAuthVersion,
            AdminUrl = adminUrl,
            DataPlaneUrl = dataPlaneUrl,
            RegionLabel = regionLabel,
            Longitude = longitude,
            Latitude = latitude,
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

        deployment.Instances.Add(initialInput is null
            ? CreateDefaultInstance(deployment.Id, hostNodeId, adminUrl, dataPlaneUrl, now)
            : CreateInitialInstance(deployment.Id, hostNodeId, initialInput, adminUrl, dataPlaneUrl, now));

        db.GatewayDeployments.Add(deployment);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out var constraint))
        {
            throw constraint switch
            {
                not null when constraint.Contains("admin", StringComparison.Ordinal)
                               || constraint.Contains("scheme_host_port_path", StringComparison.Ordinal) =>
                    BusinessErrorException.Conflict("duplicate_admin_url", "该 Admin URL 已被其他部署使用。"),
                _ => BusinessErrorException.Conflict("duplicate_deployment", "已存在同名部署。"),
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

    internal async Task<GatewayDeployment> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayDeployments
               .Include(x => x.HostNode)
               .Include(x => x.Credential)
               .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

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

        var capabilities = await db.DeploymentCapabilities
            .Where(x => ids.Contains(x.DeploymentId))
            .Select(x => new { x.DeploymentId, x.CardoAuthPresent })
            .ToDictionaryAsync(x => x.DeploymentId, x => x.CardoAuthPresent, cancellationToken);

        return ids.ToDictionary(
            x => x,
            x => new DeploymentCounts(
                applications.GetValueOrDefault(x),
                routes.GetValueOrDefault(x),
                clusters.GetValueOrDefault(x),
                capabilities.GetValueOrDefault(x)));
    }

    private static DeploymentSummary ToSummary(
        CardoDbContext db,
        GatewayDeployment deployment,
        DeploymentCounts counts)
        => new(
            deployment.Id,
            deployment.HostNodeId,
            deployment.HostNode?.Name,
            deployment.Name,
            deployment.AdminUrl,
            deployment.DataPlaneUrl,
            deployment.RegionLabel,
            deployment.Longitude,
            deployment.Latitude,
            deployment.ApisixVersion,
            deployment.PluginInventoryHash,
            deployment.PluginCatalogHash,
            deployment.PluginCatalogUpdatedAt,
            deployment.StreamSupported,
            deployment.StreamProbeError,
            deployment.StreamProbedAt,
            deployment.IdentityMode,
            deployment.Kind,
            deployment.CertificatePushEnabled,
            deployment.CardoAuthVersion,
            counts.CardoAuthPresent,
            GatewayCapabilityPolicy.For(deployment),
            deployment.UnsafePluginsEnabled,
            deployment.NativeResourcesEnabled,
            deployment.PluginInstallationsEnabled,
            deployment.AutoReconcileEnabled,
            deployment.AutoReconcileCooldownMinutes,
            deployment.LastAutoReconcileAt,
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
            RowVersion.Read(db, deployment),
            deployment.SourceAppDeploymentId);

    private static (string? RegionLabel, double? Longitude, double? Latitude) NormalizeMapCoordinates(
        string? regionLabel,
        double? longitude,
        double? latitude)
    {
        var label = GatewayValidation.OptionalText(regionLabel, 100, "区域标签");

        if (longitude is null != latitude is null)
        {
            throw BusinessErrorException.Invalid(
                "invalid_coordinates",
                "经度和纬度必须同时填写或同时留空。");
        }

        if (longitude is < -180 or > 180)
        {
            throw BusinessErrorException.Invalid("invalid_coordinates", "经度必须在 -180 到 180 之间。");
        }

        if (latitude is < -90 or > 90)
        {
            throw BusinessErrorException.Invalid("invalid_coordinates", "纬度必须在 -90 到 90 之间。");
        }

        return (label, longitude, latitude);
    }

    /// <summary>校验宿主节点存在且未删除；空值原样返回。</summary>
    private async Task<Guid?> RequireHostNodeAsync(
        Guid? hostNodeId,
        CancellationToken cancellationToken)
    {
        if (hostNodeId is null)
        {
            return null;
        }

        var exists = await db.Servers.AnyAsync(
            x => x.Id == hostNodeId && x.DeletedAt == null,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("服务器节点");
        }

        return hostNodeId;
    }

    private async Task EnsureNameAvailableAsync(
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayDeployments.AnyAsync(
            x => x.DeletedAt == null
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_deployment", "已存在同名部署。");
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

        if (!TryParseHttpEndpoint(adminUrl, out var endpoint))
        {
            return;
        }

        var endpointExists = await db.GatewayEndpoints.AnyAsync(
            x => x.Role == GatewayEndpointRoles.Admin
                 && x.DeletedAt == null
                 && x.Scheme == endpoint.Scheme
                 && x.Host == endpoint.Host
                 && x.Port == endpoint.Port
                 && x.Path == endpoint.Path
                 && (excludeId == null || x.DeploymentId != excludeId),
            cancellationToken);

        if (endpointExists)
        {
            throw BusinessErrorException.Conflict("duplicate_admin_url", "该 Admin URL 已被其他实例使用。");
        }
    }

    private async Task SyncDeploymentEndpointsAsync(
        GatewayDeployment deployment,
        string adminUrl,
        string? dataPlaneUrl,
        CancellationToken cancellationToken)
    {
        var instances = await db.GatewayInstances
            .Include(x => x.Endpoints)
            .Where(x => x.DeploymentId == deployment.Id && x.DeletedAt == null)
            .OrderByDescending(x => x.Role == GatewayInstanceRoles.Primary)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        if (instances.Count > 1)
        {
            throw BusinessErrorException.Conflict(
                "gateway_endpoints_managed_per_instance",
                "该部署有多个实例，Admin/业务地址必须按实例维护，不能直接改部署级地址。");
        }

        var now = clock.UtcNow;

        if (instances.Count == 0)
        {
            deployment.Instances.Add(CreateDefaultInstance(
                deployment.Id,
                deployment.HostNodeId,
                adminUrl,
                dataPlaneUrl,
                now));
            return;
        }

        var instance = instances[0];
        SyncEndpoint(instance, GatewayEndpointRoles.Admin, adminUrl, GatewayEndpointScopes.Internal, now);

        if (!string.IsNullOrWhiteSpace(dataPlaneUrl)
            && Uri.TryCreate(dataPlaneUrl, UriKind.Absolute, out var dataUri))
        {
            SyncEndpoint(
                instance,
                dataUri.Scheme == Uri.UriSchemeHttps
                    ? GatewayEndpointRoles.Https
                    : GatewayEndpointRoles.Http,
                dataPlaneUrl,
                GatewayEndpointScopes.Public,
                now);
        }

        instance.UpdatedAt = now;
    }

    private static GatewayInstance CreateDefaultInstance(
        Guid deploymentId,
        Guid? hostNodeId,
        string adminUrl,
        string? dataPlaneUrl,
        DateTimeOffset now)
    {
        var instance = new GatewayInstance
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Name = "default",
            Role = GatewayInstanceRoles.Primary,
            Enabled = true,
            AgentMode = GatewayAgentModes.None,
            HostNodeId = hostNodeId,
            ObservedPortMappings = "[]",
            RuntimeLimits = "{}",
            LastHealthStatus = DeploymentHealthStatuses.Unknown,
            CreatedAt = now,
            UpdatedAt = now,
        };

        SyncEndpoint(instance, GatewayEndpointRoles.Admin, adminUrl, GatewayEndpointScopes.Internal, now);

        if (!string.IsNullOrWhiteSpace(dataPlaneUrl)
            && Uri.TryCreate(dataPlaneUrl, UriKind.Absolute, out var dataUri))
        {
            SyncEndpoint(
                instance,
                dataUri.Scheme == Uri.UriSchemeHttps
                    ? GatewayEndpointRoles.Https
                    : GatewayEndpointRoles.Http,
                dataPlaneUrl,
                GatewayEndpointScopes.Public,
                now);
        }

        return instance;
    }

    private static void SyncEndpoint(
        GatewayInstance instance,
        string role,
        string? url,
        string scope,
        DateTimeOffset now)
    {
        if (!TryParseHttpEndpoint(url, out var endpoint))
        {
            return;
        }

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
                Scheme = endpoint.Scheme,
                Host = endpoint.Host,
                Port = endpoint.Port,
                Path = endpoint.Path,
                Scope = scope,
                Source = GatewayEndpointSources.Declared,
                TlsVerify = true,
                Enabled = true,
                CreatedAt = now,
                UpdatedAt = now,
            });

            return;
        }

        existing.Role = role;
        existing.Scheme = endpoint.Scheme;
        existing.Host = endpoint.Host;
        existing.Port = endpoint.Port;
        existing.Path = endpoint.Path;
        existing.Scope = scope;
        existing.UpdatedAt = now;
    }

    private static bool TryParseHttpEndpoint(string? url, out ParsedEndpoint endpoint)
    {
        endpoint = default;

        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return false;
        }

        endpoint = new ParsedEndpoint(
            uri.Scheme.ToLowerInvariant(),
            uri.Host,
            uri.Port,
            uri.AbsolutePath is "" or "/" ? string.Empty : uri.AbsolutePath);

        return true;
    }

    private readonly record struct ParsedEndpoint(
        string Scheme,
        string Host,
        int Port,
        string Path);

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

    private sealed record DeploymentCounts(
        int Applications,
        int Routes,
        int Clusters,
        bool? CardoAuthPresent);

    private static readonly DeploymentCounts EmptyCounts = new(0, 0, 0, null);
}
