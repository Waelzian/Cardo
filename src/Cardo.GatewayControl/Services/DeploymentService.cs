using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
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
    GatewayGrantService grants,
    IGatewayDataPlane apisix,
    IGatewayAdminEndpointSelector adminEndpoints,
    IEnvironmentContext envContext,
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

        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            source = source.Where(x => db.GatewayEnvironmentGrants.Any(
                g => g.DeploymentId == x.Id && g.EnvironmentId == envContext.EnvironmentId));
        }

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

        await grants.EnsureDefaultGrantAsync(
            deployment.Id,
            envContext.IsResolved ? envContext.EnvironmentId : WorkspaceDefaults.DefaultEnvironmentId,
            cancellationToken);

        await WriteAuditAsync("gateway.deployment.created", deployment.Id, actor, cancellationToken);
        return (await GetAsync(deployment.Id, cancellationToken)).Summary;
    }
}
