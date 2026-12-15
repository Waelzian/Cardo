using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 能力档案读取与升级检查。档案由插件目录探测写入；检查端点实时读取插件清单并与档案比对，
/// 不写档案、不改变发布状态。
/// </summary>
public sealed class CapabilityProfileService(
    CardoDbContext db,
    DeploymentCredentialStore credentials,
    IGatewayDataPlane apisix,
    IOptions<CardoAuthOptions> cardoAuth,
    IClock clock,
    ILogger<CapabilityProfileService> logger)
{
    public async Task<CapabilityProfileResponse> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await EnsureDeploymentAsync(deploymentId, cancellationToken);

        var capability = await db.DeploymentCapabilities
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        if (capability is null)
        {
            return new CapabilityProfileResponse(
                deploymentId,
                null,
                [],
                [],
                null,
                null,
                null,
                deployment.CardoAuthVersion,
                null,
                ["尚未探测能力档案；请先执行探测。"],
                clock.UtcNow,
                "warning");
        }

        var (verdict, warning) = ApisixCompatibility.Evaluate(capability.ApisixVersion);
        var warnings = ParseStrings(capability.Warnings);

        if (warning is not null)
        {
            warnings.Add(warning);
        }

        if (GatewayIdentityModes.UsesCardo(deployment.IdentityMode)
            && capability.CardoAuthPresent == false)
        {
            verdict = "blocking";
            warnings.Add("当前身份模式需要 cardo-auth，但最近一次探测未在网关装载该插件。");
        }

        if (!string.IsNullOrWhiteSpace(deployment.CardoAuthVersion)
            && !string.Equals(
                deployment.CardoAuthVersion,
                cardoAuth.Value.PluginVersion,
                StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add(
                $"声明的 cardo-auth 版本 {deployment.CardoAuthVersion} 与平台版本 {cardoAuth.Value.PluginVersion} 不一致。");
        }

        return new CapabilityProfileResponse(
            deploymentId,
            capability.ApisixVersion,
            ParseStrings(capability.HttpPlugins),
            ParseStrings(capability.StreamPlugins),
            capability.StreamSupported,
            capability.ControlApiSupported,
            capability.CardoAuthPresent,
            deployment.CardoAuthVersion,
            capability.CatalogHash,
            warnings,
            capability.ProbedAt,
            verdict);
    }

    public async Task<UpgradeCheckResponse> CheckAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await EnsureDeploymentAsync(deploymentId, cancellationToken);
        var stored = await db.DeploymentCapabilities
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        var keys = await credentials.FindAsync(deploymentId, cancellationToken);

        if (keys is null)
        {
            return BuildFailure("凭据缺失或无法解密，无法探测。", stored);
        }

        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
        var probe = await apisix.ProbeAsync(connection, DataPlaneKey.Viewer, cancellationToken);

        if (!probe.Reachable)
        {
            return BuildFailure(probe.Error ?? "APISIX 不可达，无法执行升级检查。", stored);
        }

        List<string> liveHttp;
        List<string> liveStream = [];

        try
        {
            liveHttp = (await apisix.ListPluginsAsync(connection, cancellationToken)).ToList();
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            logger.LogWarning(ex, "部署 {DeploymentId} 升级检查读取插件清单失败。", deploymentId);
            return BuildFailure("读取 APISIX 插件清单失败。", stored);
        }

        try
        {
            liveStream = (await apisix.ListPluginsAsync(connection, cancellationToken, "stream")).ToList();
        }
        catch (ApisixException ex) when (ex.StatusCode is 400 or 404)
        {
            // stream 未启用：空清单即可。
        }

        var storedHttp = ParseStrings(stored?.HttpPlugins);
        var storedStream = ParseStrings(stored?.StreamPlugins);
        var addedHttp = liveHttp.Except(storedHttp, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var removedHttp = storedHttp.Except(liveHttp, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var addedStream = liveStream.Except(storedStream, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var removedStream = storedStream.Except(liveStream, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var liveVersion = probe.Version ?? deployment.ApisixVersion;

        var (versionVerdict, versionWarning) = ApisixCompatibility.Evaluate(liveVersion);
        var warnings = new List<string>();
        var blocking = versionVerdict == "blocking";

        if (versionWarning is not null)
        {
            warnings.Add(versionWarning);
        }

        var referenced = await LoadReferencedPluginsAsync(deploymentId, cancellationToken);
        var missingHttp = referenced.Http.Except(liveHttp, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var missingStream = referenced.Stream.Except(liveStream, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        if (missingHttp.Count > 0)
        {
            blocking = true;
            warnings.Add($"已发布配置引用但网关未装载的 HTTP 插件：{string.Join("、", missingHttp)}。");
        }

        if (missingStream.Count > 0)
        {
            blocking = true;
            warnings.Add($"已发布配置引用但网关未装载的 stream 插件：{string.Join("、", missingStream)}。");
        }

        var catalogChanged = stored is not null
                             && !string.IsNullOrWhiteSpace(stored.CatalogHash)
                             && !string.Equals(stored.CatalogHash, deployment.PluginCatalogHash, StringComparison.Ordinal);

        var streamChanged = stored?.StreamSupported is not null
                            && deployment.StreamSupported is not null
                            && stored.StreamSupported != deployment.StreamSupported;

        var verdict = blocking
            ? "blocking"
            : versionVerdict == "warning"
              || addedHttp.Count > 0
              || removedHttp.Count > 0
              || addedStream.Count > 0
              || removedStream.Count > 0
              || catalogChanged
              || streamChanged
                ? "warning"
                : "compatible";

        return new UpgradeCheckResponse(
            stored?.ApisixVersion,
            liveVersion,
            !string.Equals(stored?.ApisixVersion, liveVersion, StringComparison.OrdinalIgnoreCase),
            addedHttp,
            removedHttp,
            addedStream,
            removedStream,
            streamChanged,
            catalogChanged,
            verdict,
            warnings,
            clock.UtcNow);
    }

    private UpgradeCheckResponse BuildFailure(string error, DeploymentCapability? stored)
        => new(
            stored?.ApisixVersion,
            null,
            false,
            [],
            [],
            [],
            [],
            false,
            false,
            "warning",
            [error],
            clock.UtcNow);

    private async Task<GatewayDeployment> EnsureDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayDeployments
               .AsNoTracking()
               .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

    /// <summary>从已发布快照收集实际引用的插件名，用于判断升级后是否缺少插件。</summary>
    private async Task<(HashSet<string> Http, HashSet<string> Stream)> LoadReferencedPluginsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var http = new HashSet<string>(StringComparer.Ordinal);
        var stream = new HashSet<string>(StringComparer.Ordinal);

        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.Id == deploymentId)
            .Select(x => new { x.AppliedReleaseId })
            .FirstOrDefaultAsync(cancellationToken);

        if (deployment?.AppliedReleaseId is not { } releaseId)
        {
            return (http, stream);
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == releaseId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshotId is not { } id)
        {
            return (http, stream);
        }

        var resources = await db.SnapshotResources
            .AsNoTracking()
            .Where(x => x.SnapshotId == id)
            .Select(x => new { x.Kind, x.Body })
            .ToListAsync(cancellationToken);

        foreach (var resource in resources)
        {
            try
            {
                if (JsonNode.Parse(resource.Body) is not JsonObject body
                    || body["plugins"] is not JsonObject plugins)
                {
                    continue;
                }

                var target = resource.Kind == SnapshotResourceKinds.StreamRoute ? stream : http;

                foreach (var pair in plugins)
                {
                    target.Add(pair.Key);
                }
            }
            catch (JsonException)
            {
                // 快照损坏由编译/对账报告，这里跳过。
            }
        }

        return (http, stream);
    }

    private static List<string> ParseStrings(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return (JsonNode.Parse(json) as JsonArray ?? [])
                .Select(x => x?.GetValue<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Cast<string>()
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
