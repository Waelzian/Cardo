using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Declarative;

/// <summary>
/// 声明式导入：dry-run 校验格式/引用/密钥/schema 与冲突；只把原生 kind 采纳为原生资源，
/// 受管 kind 仅比对与阻断，不覆盖业务模型或已发布配置。
/// </summary>
public sealed class DeclarativeImportService(
    CardoDbContext db,
    IGatewayDataPlane plane,
    DeploymentCredentialStore credentials,
    NativeResourceService nativeResources,
    AuditEventWriter audit,
    ILogger<DeclarativeImportService> logger)
{
    public async Task<DeclarativeImportResponse> ImportAsync(
        Guid deploymentId,
        DeclarativeImportRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var mode = request.Mode == "adopt-native" ? "adopt-native" : "validate";

        // 先按字节判大小再解析，避免为超大文档分配 JsonNode 树。
        if (Encoding.UTF8.GetByteCount(request.Document) > DeclarativeFormat.MaxBytes)
        {
            throw BusinessErrorException.Invalid("declarative_too_large", "文档超过 8 MB。");
        }

        var document = ParseDocument(request.Document);

        if (document["_cardo"] is not JsonObject metadata
            || !TryReadString(metadata["format"], out var format)
            || format != DeclarativeFormat.Format
            || !TryReadInt(metadata["formatVersion"], out var formatVersion)
            || formatVersion != DeclarativeFormat.Version)
        {
            throw BusinessErrorException.Invalid("declarative_invalid", "文档格式或版本不支持。");
        }

        var checksum = TryReadString(metadata["checksum"], out var value) ? value : null;

        if (!string.Equals(checksum, DeclarativeCodec.ComputeChecksum(document), StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("declarative_invalid", "校验和不匹配，文件可能被修改。");
        }

        var warnings = new List<string>();
        var items = new List<DeclarativeItemResult>();
        var source = metadata["source"] as JsonObject;
        var converged = source is not null && TryReadBool(source["converged"], out var convergedValue)
            ? convergedValue
            : true;

        if (!converged && !request.AllowUnconverged)
        {
            throw BusinessErrorException.Conflict(
                "not_converged",
                "文档来自未收敛的发布；请先收敛源部署或显式允许导入未收敛配置。");
        }

        if (!converged)
        {
            warnings.Add("文档来自未收敛的发布，导入结果可能不完整。");
        }

        if (mode == "adopt-native" && !deployment.NativeResourcesEnabled)
        {
            throw BusinessErrorException.Conflict(
                "native_disabled",
                "该部署未启用原生资源，无法采纳声明式资源。");
        }

        var snapshotHashes = await LoadManagedHashesAsync(deployment.Id, cancellationToken);
        var natives = await db.GatewayNativeResources
            .AsNoTracking()
            .Where(x => x.DeploymentId == deployment.Id)
            .ToDictionaryAsync(
                x => $"{x.Kind}:{x.ResourceId}",
                x => x,
                StringComparer.Ordinal,
                cancellationToken);

        var secretInputs = (request.Secrets ?? [])
            .GroupBy(x => $"{x.Kind}:{x.ResourceId}", StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<DeclarativeSecretInput>)x.ToList(), StringComparer.Ordinal);

        var adoptPlans = new List<AdoptPlan>();
        var referenceSets = BuildReferenceSets(document, snapshotHashes.Keys, natives.Keys);
        var (httpPlugins, streamPlugins) = await LoadLivePluginsAsync(deployment, cancellationToken, warnings);

        foreach (var section in DeclarativeFormat.Sections)
        {
            var array = document[section] as JsonArray;

            if (array is null)
            {
                continue;
            }

            var snapshotKind = DeclarativeFormat.SnapshotKindForSection(section);

            foreach (var node in array)
            {
                if (node is not JsonObject body || snapshotKind is null)
                {
                    items.Add(new DeclarativeItemResult(section, "?", "invalid", "declarative_invalid"));
                    continue;
                }

                var id = ReadId(section, body);

                if (id is null)
                {
                    items.Add(new DeclarativeItemResult(section, "?", "invalid", "missing_id"));
                    continue;
                }

                foreach (var credential in ReadCredentials(section, id, body))
                {
                    EvaluateManaged(
                        "consumers.credentials",
                        SnapshotResourceKinds.Credential,
                        credential.Key,
                        credential.Value,
                        snapshotHashes,
                        items);
                }

                var hash = ComparableHash(body);

                if (DeclarativeFormat.NativeSections.TryGetValue(section, out var nativeKind))
                {
                    EvaluateNative(
                        section,
                        nativeKind,
                        id,
                        body,
                        hash,
                        natives,
                        request.OverwriteNative,
                        items,
                        adoptPlans);
                    continue;
                }

                EvaluateManaged(section, snapshotKind, id, body, snapshotHashes, items, precomputedHash: hash);
            }
        }

        foreach (var plan in adoptPlans)
        {
            ValidateReferences(plan, referenceSets, items);
        }

        ApplySecrets(adoptPlans, secretInputs, items);

        if (adoptPlans.Count > 0)
        {
            await ValidateAdoptPlans(deployment, adoptPlans, httpPlugins, streamPlugins, items, cancellationToken);
        }

        var counts = new DeclarativeImportCounts(
            items.Count,
            items.Count(x => x.Action == "unchanged"),
            items.Count(x => x.Action == "adopt"),
            items.Count(x => x.Action == "conflict"),
            items.Count(x => x.Action == "invalid"));
        var canApply = counts.Conflict == 0 && counts.Invalid == 0 && mode == "adopt-native";

        if (request.DryRun || mode == "validate")
        {
            return new DeclarativeImportResponse(mode, request.DryRun, canApply, counts, items, warnings);
        }

        if (!canApply)
        {
            throw BusinessErrorException.Conflict(
                "import_has_blocking",
                "导入存在阻断项；请先处理冲突或无效资源。");
        }

        var applied = 0;

        foreach (var plan in adoptPlans.Where(x => x.Action == "adopt"))
        {
            if (plan.Existing is not null)
            {
                var existing = await nativeResources.GetAsync(
                    deployment.Id,
                    plan.NativeKind,
                    plan.ResourceId,
                    cancellationToken);

                await nativeResources.UpdateAsync(
                    deployment.Id,
                    plan.NativeKind,
                    plan.ResourceId,
                    new UpdateNativeResourceRequest(
                        plan.Body,
                        plan.SecretFields,
                        true,
                        existing.Version),
                    actor,
                    cancellationToken);
            }
            else
            {
                await nativeResources.CreateAsync(
                    deployment.Id,
                    new CreateNativeResourceRequest(
                        plan.NativeKind,
                        plan.ResourceId,
                        plan.Body,
                        plan.SecretFields,
                        true),
                    actor,
                    cancellationToken);
            }

            applied++;
        }

        await audit.WriteAsync(
            "gateway.declarative.imported",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                adopted = applied,
                unchanged = counts.Unchanged,
                conflicts = counts.Conflict,
                checksum,
            }),
            actor.IpAddress,
            cancellationToken);

        return new DeclarativeImportResponse(mode, request.DryRun, true, counts, items, warnings);
    }

    private async Task ValidateAdoptPlans(
        GatewayDeployment deployment,
        List<AdoptPlan> plans,
        IReadOnlySet<string>? httpPlugins,
        IReadOnlySet<string>? streamPlugins,
        List<DeclarativeItemResult> items,
        CancellationToken cancellationToken)
    {
        var keys = await credentials.FindAsync(deployment.Id, cancellationToken);

        if (keys is null)
        {
            MarkAdoptInvalid(items, "credential_missing");
            return;
        }

        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);

        foreach (var plan in plans.Where(x => x.Action == "adopt"))
        {
            if (plan.Body["plugins"] is JsonObject plugins)
            {
                var (allowed, subsystem) = plan.Section == "services" || plan.Section == "plugin_configs"
                    ? (httpPlugins, "http")
                    : (streamPlugins, "stream");

                if (allowed is not null)
                {
                    var missing = plugins.Select(x => x.Key).Where(x => !allowed.Contains(x)).ToList();

                    if (missing.Count > 0)
                    {
                        SetItem(items, plan.Section, plan.ResourceId, "invalid",
                            $"plugin_not_loaded:{subsystem}:{string.Join(",", missing)}");
                        continue;
                    }
                }
            }

            try
            {
                var result = await plane.ValidateSchemaAsync(
                    connection,
                    plan.Section,
                    BuildProbeBody(plan),
                    cancellationToken);

                if (!result.Ok)
                {
                    SetItem(items, plan.Section, plan.ResourceId, "invalid",
                        $"invalid_schema:{result.Error}");
                }
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                logger.LogWarning(ex, "声明式导入 schema 校验失败：{Kind}/{Id}", plan.Section, plan.ResourceId);
                SetItem(items, plan.Section, plan.ResourceId, "invalid", "schema_validation_failed");
            }
        }
    }

    private static JsonNode BuildProbeBody(AdoptPlan plan)
    {
        var body = (JsonObject)plan.Body.DeepClone();
        body["id"] ??= plan.ResourceId;
        return body;
    }

    private async Task<(IReadOnlySet<string>? Http, IReadOnlySet<string>? Stream)> LoadLivePluginsAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken,
        List<string> warnings)
    {
        var keys = await credentials.FindAsync(deployment.Id, cancellationToken);

        if (keys is null)
        {
            warnings.Add("凭据缺失，跳过插件装载检查。");
            return (null, null);
        }

        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);

        try
        {
            var http = await plane.ListPluginsAsync(connection, cancellationToken);
            IReadOnlyList<string> stream = [];

            try
            {
                stream = await plane.ListPluginsAsync(connection, cancellationToken, "stream");
            }
            catch (ApisixException ex) when (ex.StatusCode is 400 or 404)
            {
                // stream 未启用。
            }

            return (http.ToHashSet(StringComparer.Ordinal), stream.ToHashSet(StringComparer.Ordinal));
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            logger.LogWarning(ex, "声明式导入读取插件清单失败。");
            warnings.Add("无法读取 APISIX 插件清单，已跳过插件装载检查。");
            return (null, null);
        }
    }

    private static void EvaluateManaged(
        string section,
        string snapshotKind,
        string id,
        JsonObject body,
        IReadOnlyDictionary<string, string> snapshotHashes,
        List<DeclarativeItemResult> items,
        string? precomputedHash = null)
    {
        var key = $"{snapshotKind}:{id}";
        var hash = precomputedHash ?? ComparableHash(body);

        if (snapshotHashes.TryGetValue(key, out var expected) && string.Equals(expected, hash, StringComparison.Ordinal))
        {
            items.Add(new DeclarativeItemResult(section, id, "unchanged", null));
            return;
        }

        items.Add(new DeclarativeItemResult(
            section,
            id,
            "conflict",
            snapshotHashes.ContainsKey(key) ? "managed_kind_conflict" : "managed_resource_absent"));
    }

    private static void EvaluateNative(
        string section,
        string nativeKind,
        string id,
        JsonObject body,
        string hash,
        IReadOnlyDictionary<string, GatewayNativeResource> natives,
        bool overwriteNative,
        List<DeclarativeItemResult> items,
        List<AdoptPlan> plans)
    {
        natives.TryGetValue($"{nativeKind}:{id}", out var existing);

        if (existing is null)
        {
            items.Add(new DeclarativeItemResult(section, id, "adopt", null));
            plans.Add(new AdoptPlan(section, nativeKind, id, body, [], null, "adopt"));
            return;
        }

        if (string.Equals(ComparableHash(ParseBody(existing.Body)), hash, StringComparison.Ordinal))
        {
            items.Add(new DeclarativeItemResult(section, id, "unchanged", null));
            return;
        }

        if (!overwriteNative)
        {
            items.Add(new DeclarativeItemResult(section, id, "conflict", "native_resource_exists"));
            return;
        }

        items.Add(new DeclarativeItemResult(section, id, "adopt", "overwrite_native"));
        plans.Add(new AdoptPlan(section, nativeKind, id, body, [], existing, "adopt"));
    }

    private static void ValidateReferences(
        AdoptPlan plan,
        ReferenceSets sets,
        List<DeclarativeItemResult> items)
    {
        foreach (var (field, set, label) in new[]
                 {
                     ("upstream_id", sets.Upstreams, "upstream"),
                     ("service_id", sets.Services, "service"),
                     ("plugin_config_id", sets.PluginConfigs, "plugin_config"),
                     ("consumer_group_id", sets.ConsumerGroups, "consumer_group"),
                 })
        {
            if (TryReadString(plan.Body[field], out var value) && value.Length > 0)
            {
                if (!set.Contains(value))
                {
                    SetItem(items, plan.Section, plan.ResourceId, "invalid", $"missing_reference:{label}:{value}");
                    return;
                }
            }
        }
    }

    private static void ApplySecrets(
        List<AdoptPlan> plans,
        IReadOnlyDictionary<string, IReadOnlyList<DeclarativeSecretInput>> secretInputs,
        List<DeclarativeItemResult> items)
    {
        foreach (var plan in plans.Where(x => x.Action == "adopt"))
        {
            var keys = new[]
            {
                $"{plan.NativeKind}:{plan.ResourceId}",
                $"{plan.Section}:{plan.ResourceId}",
            };
            var provided = keys
                .Where(secretInputs.ContainsKey)
                .SelectMany(key => secretInputs[key])
                .ToList();

            foreach (var secret in provided)
            {
                try
                {
                    SecretPaths.Set(plan.Body, secret.FieldPath, secret.Value);
                    plan.SecretFields.Add(secret.FieldPath);
                }
                catch (InvalidOperationException)
                {
                    // 路径与 body 不匹配时按缺失处理。
                }
            }

            var markers = new List<string>();
            CollectMarkers(plan.Body, string.Empty, markers);

            if (markers.Count > 0)
            {
                SetItem(items, plan.Section, plan.ResourceId, "invalid",
                    $"missing_secret:{string.Join(",", markers)}");
            }
        }
    }

    private static void CollectMarkers(JsonNode? node, string path, List<string> found)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var pair in obj)
                {
                    CollectMarkers(pair.Value, path.Length == 0 ? pair.Key : $"{path}.{pair.Key}", found);
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    CollectMarkers(array[i], $"{path}[{i}]", found);
                }

                break;
            case JsonValue value:
                if (value.TryGetValue<string>(out var text)
                    && text == DeclarativeFormat.SecretMarker)
                {
                    found.Add(path);
                }

                break;
        }
    }

    private async Task<Dictionary<string, string>> LoadManagedHashesAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.Id == deploymentId)
            .Select(x => new { x.AppliedReleaseId })
            .FirstAsync(cancellationToken);

        if (deployment.AppliedReleaseId is not { } releaseId)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == releaseId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshotId is not { } id)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var resources = await db.SnapshotResources
            .AsNoTracking()
            .Where(x => x.SnapshotId == id)
            .Select(x => new { x.Kind, x.ResourceId, x.Body })
            .ToListAsync(cancellationToken);

        return resources.ToDictionary(
            x => $"{x.Kind}:{x.ResourceId}",
            x => ComparableHash(ParseBody(x.Body)),
            StringComparer.Ordinal);
    }

    private static ReferenceSets BuildReferenceSets(
        JsonObject document,
        IEnumerable<string> snapshotKeys,
        IEnumerable<string> nativeKeys)
    {
        var upstreams = new HashSet<string>(StringComparer.Ordinal);
        var services = new HashSet<string>(StringComparer.Ordinal);
        var pluginConfigs = new HashSet<string>(StringComparer.Ordinal);
        var groups = new HashSet<string>(StringComparer.Ordinal);

        foreach (var section in DeclarativeFormat.Sections)
        {
            if (document[section] is not JsonArray array)
            {
                continue;
            }

            foreach (var node in array.OfType<JsonObject>())
            {
                var id = ReadId(section, node);

                if (id is null)
                {
                    continue;
                }

                switch (section)
                {
                    case "upstreams":
                        upstreams.Add(id);
                        break;
                    case "services":
                        services.Add(id);
                        break;
                    case "plugin_configs":
                        pluginConfigs.Add(id);
                        break;
                    case "consumer_groups":
                        groups.Add(id);
                        break;
                }
            }
        }

        foreach (var key in snapshotKeys.Concat(nativeKeys))
        {
            var parts = key.Split(':', 2);

            if (parts.Length != 2)
            {
                continue;
            }

            switch (parts[0])
            {
                case SnapshotResourceKinds.Upstream:
                    upstreams.Add(parts[1]);
                    break;
                case SnapshotResourceKinds.Service:
                    services.Add(parts[1]);
                    break;
                case SnapshotResourceKinds.PluginConfig:
                    pluginConfigs.Add(parts[1]);
                    break;
                case SnapshotResourceKinds.ConsumerGroup:
                    groups.Add(parts[1]);
                    break;
            }
        }

        return new ReferenceSets(upstreams, services, pluginConfigs, groups);
    }

    private static JsonObject ParseDocument(string text)
    {
        try
        {
            return DeclarativeCodec.Parse(text) as JsonObject
                   ?? throw new JsonException("root");
        }
        catch (Exception ex) when (ex is JsonException or YamlDotNet.Core.YamlException or InvalidCastException)
        {
            throw BusinessErrorException.Invalid("declarative_invalid", "文档不是合法的 JSON/YAML。");
        }
    }

    private static string? ReadId(string section, JsonObject body)
    {
        var field = section == "consumers" ? "username" : "id";
        return TryReadString(body[field], out var value) && value.Length > 0 ? value : null;
    }

    /// <summary>类型安全的字符串读取：非字符串值按缺失处理，不抛异常。</summary>
    private static bool TryReadString(JsonNode? node, out string value)
    {
        if (node is JsonValue jsonValue
            && jsonValue.TryGetValue<string>(out var text)
            && text is not null)
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryReadInt(JsonNode? node, out int value)
    {
        value = 0;

        return node is JsonValue jsonValue && jsonValue.TryGetValue(out value);
    }

    private static bool TryReadBool(JsonNode? node, out bool value)
    {
        value = false;

        return node is JsonValue jsonValue && jsonValue.TryGetValue(out value);
    }

    private static IEnumerable<KeyValuePair<string, JsonObject>> ReadCredentials(
        string section,
        string username,
        JsonObject body)
    {
        if (section != "consumers" || body["credentials"] is not JsonArray credentials)
        {
            yield break;
        }

        foreach (var node in credentials.OfType<JsonObject>())
        {
            if (TryReadString(node["id"], out var id) && id.Length > 0)
            {
                yield return new KeyValuePair<string, JsonObject>($"{username}/{id}", node);
            }
        }
    }

    private static JsonObject ParseBody(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    /// <summary>比较用哈希：去掉 Cardo 标签与 APISIX 时间字段，并把两种密钥标记归一。</summary>
    private static string ComparableHash(JsonObject body)
    {
        var clone = (JsonObject)body.DeepClone();
        Strip(clone);
        return ResourceNormalizer.Hash(clone);
    }

    private static void Strip(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                obj.Remove("labels");
                obj.Remove("_meta");
                obj.Remove("create_time");
                obj.Remove("update_time");

                foreach (var pair in obj.ToList())
                {
                    if (pair.Value is JsonValue value
                        && value.TryGetValue<string>(out var text)
                        && text is "__cardo_secret__" or DeclarativeFormat.SecretMarker)
                    {
                        obj[pair.Key] = "__secret__";
                        continue;
                    }

                    Strip(pair.Value);
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue value
                        && value.TryGetValue<string>(out var text)
                        && text is "__cardo_secret__" or DeclarativeFormat.SecretMarker)
                    {
                        array[i] = "__secret__";
                        continue;
                    }

                    Strip(array[i]);
                }

                break;
        }
    }

    private static void MarkAdoptInvalid(List<DeclarativeItemResult> items, string reason)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Action == "adopt")
            {
                items[i] = items[i] with { Action = "invalid", Reason = reason };
            }
        }
    }

    private static void SetItem(
        List<DeclarativeItemResult> items,
        string section,
        string id,
        string action,
        string reason)
    {
        var index = items.FindIndex(x => x.Kind == section && x.Id == id);

        if (index >= 0)
        {
            items[index] = new DeclarativeItemResult(section, id, action, reason);
        }
        else
        {
            items.Add(new DeclarativeItemResult(section, id, action, reason));
        }
    }

    private sealed record AdoptPlan(
        string Section,
        string NativeKind,
        string ResourceId,
        JsonObject Body,
        List<string> SecretFields,
        GatewayNativeResource? Existing,
        string Action);

    private sealed record ReferenceSets(
        HashSet<string> Upstreams,
        HashSet<string> Services,
        HashSet<string> PluginConfigs,
        HashSet<string> ConsumerGroups);
}
