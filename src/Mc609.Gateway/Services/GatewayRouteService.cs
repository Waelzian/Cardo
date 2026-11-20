using System.Text.Json;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;
using Mc609.Platform;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Gateway.Services;

/// <summary>路由管理。保护类型与资源/Scope 的引用一致性在这里校验，编译前再次经过 YARP 校验。</summary>
public sealed class GatewayRouteService(
    Mc609DbContext db,
    GatewayConfigWriter writer,
    AuditLogWriter audit,
    IClock clock)
{
    public Task<GatewaySaveResult<GatewayRouteSummary>> CreateAsync(
        Guid applicationId,
        CreateGatewayRouteInput input,
        GatewayActor actor,
        CancellationToken cancellationToken)
        => writer.SaveAsync(
            async token =>
            {
                var application = await db.GatewayApplications
                                      .FirstOrDefaultAsync(x => x.Id == applicationId, token)
                                  ?? throw BusinessErrorException.NotFound("业务应用");

                var normalized = await ValidateAsync(input, token);
                await EnsureNameAvailableAsync(input.Name, null, token);
                await EnsureMatchAvailableAsync(
                    normalized,
                    excludeRouteId: null,
                    token);

                var now = clock.UtcNow;
                var route = new GatewayRoute
                {
                    Id = Guid.CreateVersion7(),
                    ApplicationId = application.Id,
                    ClusterId = input.ClusterId,
                    CreatedAt = now,
                    UpdatedAt = now,
                };

                Apply(route, input, normalized);
                db.GatewayRoutes.Add(route);

                await SaveWithNameConflictAsync(token);

                await WriteAuditAsync("gateway.route.created", actor, route.Id,
                    JsonSerializer.Serialize(new { route.Name, route.Protection, route.ClusterId }), token);

                return await GetSummaryAsync(route.Id, token);
            },
            actor.Id,
            cancellationToken);

    public Task<GatewaySaveResult<GatewayRouteSummary>> UpdateAsync(
        Guid id,
        UpdateGatewayRouteInput input,
        GatewayActor actor,
        CancellationToken cancellationToken)
        => writer.SaveAsync(
            async token =>
            {
                var route = await db.GatewayRoutes.FirstOrDefaultAsync(x => x.Id == id, token)
                            ?? throw BusinessErrorException.NotFound("路由");

                var normalized = await ValidateAsync(input, token);
                await EnsureNameAvailableAsync(input.Name, id, token);
                await EnsureMatchAvailableAsync(
                    normalized,
                    excludeRouteId: id,
                    token);

                Apply(route, input, normalized);
                route.UpdatedAt = clock.UtcNow;

                await SaveWithNameConflictAsync(token);

                await WriteAuditAsync("gateway.route.updated", actor, route.Id,
                    JsonSerializer.Serialize(new { route.Name, route.Protection, route.ClusterId }), token);

                return await GetSummaryAsync(route.Id, token);
            },
            actor.Id,
            cancellationToken);

    public Task<GatewaySaveResult<GatewayDeleteResult>> DeleteAsync(
        Guid id,
        GatewayActor actor,
        CancellationToken cancellationToken)
        => writer.SaveAsync(
            async token =>
            {
                var route = await db.GatewayRoutes.FirstOrDefaultAsync(x => x.Id == id, token)
                            ?? throw BusinessErrorException.NotFound("路由");

                db.GatewayRoutes.Remove(route);
                await SaveWithConflictAsync(token);
                await WriteAuditAsync("gateway.route.deleted", actor, id,
                    JsonSerializer.Serialize(new { route.Name }), token);

                return new GatewayDeleteResult(0);
            },
            actor.Id,
            cancellationToken);

    public async Task<GatewayRouteSummary> GetSummaryAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await (
                from route in db.GatewayRoutes.AsNoTracking()
                join application in db.GatewayApplications.AsNoTracking()
                    on route.ApplicationId equals application.Id
                join cluster in db.GatewayClusters.AsNoTracking()
                    on route.ClusterId equals cluster.Id
                where route.Id == id
                select new { route, application, cluster })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw BusinessErrorException.NotFound("路由");

        return GatewayModelMapper.ToSummary(row.route, row.application, row.cluster);
    }

    private async Task<NormalizedRoute> ValidateAsync(
        CreateGatewayRouteInput input,
        CancellationToken cancellationToken)
        => await NormalizeAsync(
            input.Name, input.Protection, input.ResourceIdentifier, input.RequiredScopes,
            input.StripAuthorization, input.Hosts, input.PathPrefix, input.PathPattern,
            input.StripPrefix, input.Methods, input.Order, input.ClusterId, cancellationToken);

    private async Task<NormalizedRoute> ValidateAsync(
        UpdateGatewayRouteInput input,
        CancellationToken cancellationToken)
        => await NormalizeAsync(
            input.Name, input.Protection, input.ResourceIdentifier, input.RequiredScopes,
            input.StripAuthorization, input.Hosts, input.PathPrefix, input.PathPattern,
            input.StripPrefix, input.Methods, input.Order, input.ClusterId, cancellationToken);

    private async Task<NormalizedRoute> NormalizeAsync(
        string rawName,
        string rawProtection,
        string? rawResource,
        IReadOnlyList<string>? rawScopes,
        bool stripAuthorization,
        IReadOnlyList<string>? rawHosts,
        string? rawPrefix,
        string? rawPattern,
        bool stripPrefix,
        IReadOnlyList<string>? rawMethods,
        int order,
        Guid clusterId,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.ValidateName(rawName, "路由名称");
        var protection = rawProtection.Trim().ToLowerInvariant();
        GatewayValidation.ValidateProtection(protection);

        var cluster = await db.GatewayClusters
                          .AsNoTracking()
                          .Include(x => x.Destinations)
                          .FirstOrDefaultAsync(x => x.Id == clusterId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("上游集群");

        if (!cluster.Enabled || !cluster.Destinations.Any(x => x.Enabled))
        {
            throw Invalid("上游集群必须启用且至少有一个启用的目标实例。");
        }

        var hosts = GatewayValidation.ValidateHosts(rawHosts);
        var prefix = GatewayValidation.ValidatePathPrefix(rawPrefix);
        var pattern = GatewayValidation.ValidatePathPattern(rawPattern);
        GatewayValidation.ValidatePathCombination(prefix, pattern);
        GatewayValidation.ValidateMatch(hosts, prefix, pattern);
        var methods = GatewayValidation.ValidateMethods(rawMethods);
        var orderValue = GatewayValidation.ValidateOrder(order);

        string? resource = null;
        IReadOnlyList<string> scopes = [];

        if (protection == GatewayProtections.Bearer)
        {
            resource = string.IsNullOrWhiteSpace(rawResource) ? null : rawResource.Trim();
            if (resource is null)
            {
                throw Invalid("bearer 路由必须选择业务资源。");
            }

            var resourceRow = await db.OidcResources
                                  .AsNoTracking()
                                  .FirstOrDefaultAsync(x => x.Identifier == resource, cancellationToken)
                              ?? throw Invalid("所选业务资源不存在。");

            if (!resourceRow.Enabled)
            {
                throw Invalid("所选业务资源已停用。");
            }

            scopes = GatewayValidation.ValidateScopes(rawScopes);
            var allowed = await db.OidcScopes
                .AsNoTracking()
                .Where(x => x.ResourceId == resourceRow.Id)
                .Select(x => x.Name)
                .ToListAsync(cancellationToken);

            var invalid = scopes.Except(allowed, StringComparer.Ordinal).ToList();
            if (invalid.Count > 0)
            {
                throw Invalid($"Scope 不属于所选资源：{string.Join(", ", invalid)}。");
            }

            stripAuthorization = true;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(rawResource))
            {
                throw Invalid("非 bearer 路由不能绑定资源。");
            }

            if (GatewayValidation.ValidateScopes(rawScopes).Count > 0)
            {
                throw Invalid("非 bearer 路由不能设置必需 Scope。");
            }
        }

        if (stripPrefix && prefix is null)
        {
            throw Invalid("stripPrefix 只能在路径前缀存在时开启。");
        }

        return new NormalizedRoute(
            clusterId, name, protection, resource, scopes, stripAuthorization,
            hosts, prefix, pattern, stripPrefix, methods, orderValue);
    }

    private static void Apply(GatewayRoute route, CreateGatewayRouteInput input, NormalizedRoute normalized)
        => Apply(
            route,
            normalized,
            input.DisplayName,
            input.Enabled,
            GatewayModelMapper.BuildYarpJson(input.Metadata));

    private static void Apply(GatewayRoute route, UpdateGatewayRouteInput input, NormalizedRoute normalized)
        => Apply(
            route,
            normalized,
            input.DisplayName,
            input.Enabled,
            GatewayModelMapper.BuildYarpJson(input.Metadata));

    private static void Apply(
        GatewayRoute route,
        NormalizedRoute normalized,
        string displayName,
        bool enabled,
        string yarpJson)
    {
        // 服务层复验（与集群服务同一模式）：端点层解析可能被绕过时仍有防线。
        GatewayYarpExtensionParser.ParseMetadataOnly(yarpJson, $"路由 {normalized.Name}");

        route.Name = normalized.Name;
        route.DisplayName = GatewayValidation.ValidateDisplayName(displayName, "路由显示名称");
        route.ClusterId = normalized.ClusterId;
        route.Protection = normalized.Protection;
        route.ResourceIdentifier = normalized.Resource;
        route.RequiredScopes = normalized.Scopes.ToArray();
        route.StripAuthorization = normalized.StripAuthorization;
        route.Hosts = normalized.Hosts.ToArray();
        route.PathPrefix = normalized.Prefix;
        route.PathPattern = normalized.Pattern;
        route.StripPrefix = normalized.Prefix is not null && normalized.StripPrefix;
        route.Methods = normalized.Methods.ToArray();
        route.Order = normalized.Order;
        route.YarpJson = yarpJson;
        route.Enabled = enabled;
    }

    private async Task EnsureNameAvailableAsync(string rawName, Guid? excludeId, CancellationToken token)
    {
        var name = rawName.Trim();
        if (await db.GatewayRoutes.AnyAsync(
                x => x.Name == name && (excludeId == null || x.Id != excludeId),
                token))
        {
            throw BusinessErrorException.Conflict("name_conflict", "路由名称已被使用。");
        }
    }

    private async Task EnsureMatchAvailableAsync(
        NormalizedRoute normalized,
        Guid? excludeRouteId,
        CancellationToken token)
    {
        var effectivePath = normalized.Pattern
                            ?? (normalized.Prefix is not null
                                ? normalized.Prefix + "/{**catch-all}"
                                : "/{**catch-all}");

        // 平台级去重：跨应用的同匹配组合同样拒绝，避免一条路由被另一应用
        // 的同条件路由静默遮蔽（规格 5.2）。
        var candidates = await db.GatewayRoutes
            .AsNoTracking()
            .Where(x => excludeRouteId == null || x.Id != excludeRouteId)
            .Select(x => new { x.Id, x.Hosts, x.PathPrefix, x.PathPattern, x.Methods })
            .ToListAsync(token);

        foreach (var candidate in candidates)
        {
            var candidatePath = candidate.PathPattern
                                ?? (candidate.PathPrefix is not null
                                    ? candidate.PathPrefix + "/{**catch-all}"
                                    : "/{**catch-all}");

            if (candidatePath == effectivePath
                && candidate.Hosts.ToHashSet(StringComparer.Ordinal)
                    .SetEquals(normalized.Hosts)
                && candidate.Methods.ToHashSet(StringComparer.Ordinal)
                    .SetEquals(normalized.Methods))
            {
                throw BusinessErrorException.Conflict(
                    "route_conflict",
                    "已存在 Host、路径与方法完全相同的路由（与其他应用的路由冲突）。");
            }
        }
    }

    private async Task SaveWithNameConflictAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("name_conflict", "路由名称已被使用。");
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict(
                "concurrency_conflict",
                "该路由已被他人修改，请刷新后重试。");
        }
    }

    private async Task SaveWithConflictAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict(
                "concurrency_conflict",
                "该路由已被他人修改，请刷新后重试。");
        }
    }

    private Task WriteAuditAsync(
        string action,
        GatewayActor actor,
        Guid targetId,
        string detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_route",
            targetId.ToString(),
            detail,
            actor.Ip,
            cancellationToken);

    private static BusinessErrorException Invalid(string message)
        => BusinessErrorException.Invalid("gateway_validation_failed", message);

    private sealed record NormalizedRoute(
        Guid ClusterId,
        string Name,
        string Protection,
        string? Resource,
        IReadOnlyList<string> Scopes,
        bool StripAuthorization,
        IReadOnlyList<string> Hosts,
        string? Prefix,
        string? Pattern,
        bool StripPrefix,
        IReadOnlyList<string> Methods,
        int Order);
}
