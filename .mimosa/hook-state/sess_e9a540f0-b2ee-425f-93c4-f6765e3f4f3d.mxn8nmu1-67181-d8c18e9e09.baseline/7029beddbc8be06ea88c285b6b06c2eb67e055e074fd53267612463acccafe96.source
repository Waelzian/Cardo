using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>恢复前的格式、引用、证书与凭据校验。</summary>
public sealed partial class DeploymentRestoreService
{
    private async Task<RestorePlan> BuildPlanAsync(
        RestoreDeploymentRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Backup))
        {
            throw BusinessErrorException.Invalid("backup_invalid", "备份内容为空。");
        }

        if (Encoding.UTF8.GetByteCount(request.Backup) > DeploymentBackupService.MaxBytes)
        {
            throw BusinessErrorException.Invalid("backup_too_large", "备份超过 16 MB。");
        }

        JsonObject document;

        try
        {
            document = JsonNode.Parse(request.Backup) as JsonObject
                       ?? throw new JsonException("root");
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid("backup_invalid", "备份不是合法 JSON。");
        }

        var conflicts = new List<string>();
        var warnings = new List<string>();

        if (!string.Equals(Text(document, "format"), DeploymentBackupService.Format, StringComparison.Ordinal)
            || Int(document, "formatVersion") != DeploymentBackupService.FormatVersion)
        {
            throw BusinessErrorException.Invalid("backup_invalid", "备份格式或版本不支持。");
        }

        var checksum = Text(document, "checksum");

        if (string.IsNullOrWhiteSpace(checksum)
            || !string.Equals(checksum, DeploymentBackupService.ComputeChecksum(document), StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("backup_invalid", "备份校验和不匹配，文件可能被修改。");
        }

        var source = document["source"] as JsonObject;
        var sourceDeploymentId = Guid.TryParse(Text(source, "deploymentId"), out var sourceId)
            ? sourceId
            : Guid.Empty;
        var model = document["model"] as JsonObject
                    ?? throw BusinessErrorException.Invalid("backup_invalid", "备份缺少 model。");
        var settings = document["settings"] as JsonObject ?? new JsonObject();

        var name = GatewayValidation.RequiredText(request.Name, 100, "部署名称");
        var adminUrl = GatewayValidation.NormalizeAdminUrl(request.AdminUrl);

        if (await db.GatewayDeployments.AnyAsync(
                x => x.DeletedAt == null && x.Name == name,
                cancellationToken))
        {
            conflicts.Add($"已存在同名部署 {name}。");
        }

        if (await db.GatewayDeployments.AnyAsync(
                x => x.AdminUrl == adminUrl && x.DeletedAt == null,
                cancellationToken))
        {
            conflicts.Add($"Admin URL {adminUrl} 已被其他部署使用。");
        }

        var applications = Rows(model, "applications");
        var routes = Rows(model, "routes");
        var bindings = Rows(model, "routeBindings");
        var clusters = Rows(model, "clusters");
        var destinations = Rows(model, "destinations");
        var certificates = Rows(model, "certificates");
        var consumers = Rows(model, "consumers");
        var groups = Rows(model, "consumerGroups");
        var credentials = Rows(model, "credentials");
        var metadata = Rows(model, "pluginMetadata");
        var nativeResources = Rows(model, "nativeResources");
        var patches = Rows(model, "resourcePatches");

        var applicationIds = Ids(applications);
        var routeIds = Ids(routes);
        var clusterIds = Ids(clusters);
        var certificateIds = Ids(certificates);
        var consumerIds = Ids(consumers);
        var groupIds = Ids(groups);

        foreach (var route in routes)
        {
            var appId = Text(route, "applicationId");

            if (appId is null || !applicationIds.Contains(appId))
            {
                conflicts.Add($"路由 {Text(route, "name") ?? "?"} 引用了备份中不存在的应用。");
            }

            var clusterId = Text(route, "upstreamClusterId");

            if (clusterId is not null && !clusterIds.Contains(clusterId))
            {
                conflicts.Add($"路由 {Text(route, "name") ?? "?"} 引用了备份中不存在的上游集群。");
            }
        }

        foreach (var binding in bindings)
        {
            if (Text(binding, "routeId") is not { } routeId || !routeIds.Contains(routeId))
            {
                conflicts.Add("路由与调用方绑定引用了备份中不存在的路由。");
            }

            if (Text(binding, "consumerId") is { } consumerId && !consumerIds.Contains(consumerId))
            {
                conflicts.Add("路由与调用方绑定引用了备份中不存在的调用方。");
            }

            if (Text(binding, "consumerGroupId") is { } groupId && !groupIds.Contains(groupId))
            {
                conflicts.Add("路由与调用方绑定引用了备份中不存在的调用方组。");
            }
        }

        foreach (var destination in destinations)
        {
            if (Text(destination, "clusterId") is not { } clusterId || !clusterIds.Contains(clusterId))
            {
                conflicts.Add("目标实例引用了备份中不存在的上游集群。");
            }
        }

        foreach (var consumer in consumers)
        {
            if (Text(consumer, "consumerGroupId") is { } groupId && !groupIds.Contains(groupId))
            {
                conflicts.Add($"调用方 {Text(consumer, "username") ?? "?"} 引用了备份中不存在的调用方组。");
            }
        }

        foreach (var cluster in clusters)
        {
            if (Text(cluster, "tlsClientCertBindingId") is { } bindingId
                && !certificateIds.Contains(bindingId))
            {
                conflicts.Add($"上游集群 {Text(cluster, "name") ?? "?"} 引用了备份中不存在的客户端证书绑定。");
            }
        }

        var excludedCertificates = new HashSet<string>(StringComparer.Ordinal);
        var centralCertificateIds = certificates
            .Select(x => ParseGuid(Text(x, "certificateId")))
            .Where(x => x != Guid.Empty)
            .Distinct()
            .ToList();
        var existingCertificates = await certificateQuery.FindManyAsync(
            centralCertificateIds,
            cancellationToken);

        foreach (var certificate in certificates)
        {
            var bindingId = Text(certificate, "id") ?? string.Empty;
            var centralId = ParseGuid(Text(certificate, "certificateId"));

            if (centralId == Guid.Empty
                || !existingCertificates.ContainsKey(centralId))
            {
                excludedCertificates.Add(bindingId);
                warnings.Add(
                    $"证书绑定 {Text(certificate, "name") ?? "?"} 引用的平台证书不存在，未恢复。");
            }
        }

        foreach (var cluster in clusters)
        {
            if (Text(cluster, "tlsClientCertBindingId") is { } excludedRef
                && excludedCertificates.Contains(excludedRef))
            {
                conflicts.Add($"上游集群 {Text(cluster, "name") ?? "?"} 引用了未恢复的证书绑定。");
            }
        }

        foreach (var patch in patches)
        {
            var kind = Text(patch, "kind") ?? string.Empty;
            var resourceId = Text(patch, "resourceId") ?? string.Empty;

            var known = kind switch
            {
                "route" => routeIds.Contains(resourceId),
                "upstream" => clusterIds.Contains(resourceId),
                "ssl" => certificateIds.Contains(resourceId) && !excludedCertificates.Contains(resourceId),
                "global_rule" => resourceId == sourceDeploymentId.ToString(),
                _ => true,
            };

            if (!known)
            {
                conflicts.Add($"资源补丁 {kind}/{resourceId} 引用了备份中不存在的资源。");
            }
        }

        var existingHashes = await db.GatewayConsumerCredentials
            .Select(x => x.IdentityHash)
            .ToListAsync(cancellationToken);
        var hashSet = existingHashes.ToHashSet(StringComparer.Ordinal);

        foreach (var credential in credentials)
        {
            var hash = Text(credential, "identityHash") ?? Text(credential, "keyHash");

            if (hash is not null && hashSet.Contains(hash))
            {
                warnings.Add("存在与其他部署重复的凭据身份哈希，恢复时将跳过该凭据。");
            }
        }

        var counts = new RestoreCounts(
            applications.Count,
            routes.Count,
            clusters.Count,
            destinations.Count,
            certificates.Count - excludedCertificates.Count,
            consumers.Count,
            groups.Count,
            credentials.Count,
            model["globalPlugins"] is null ? 0 : 1,
            metadata.Count,
            nativeResources.Count,
            patches.Count);

        return new RestorePlan(
            model,
            sourceDeploymentId,
            checksum,
            Text(settings, "identityMode") ?? GatewayIdentityModes.Cardo,
            Bool(settings, "unsafePluginsEnabled"),
            Bool(settings, "nativeResourcesEnabled", fallback: true),
            Bool(settings, "pluginInstallationsEnabled"),
            counts,
            conflicts,
            warnings,
            excludedCertificates,
            hashSet);
    }
}
