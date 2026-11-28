using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 受管资源上的原生字段补丁：插件安全校验与合并。
/// 保护字段与已知字段由 <see cref="PatchRules"/> 维护。
/// </summary>
public static class PatchMerger
{
    public static void ApplyAll(CompileContext context)
    {
        foreach (var patch in context.Input.ResourcePatches
                     .OrderBy(x => x.Kind, StringComparer.Ordinal)
                     .ThenBy(x => x.ResourceId, StringComparer.Ordinal))
        {
            var kind = patch.Kind;
            var resourceId = patch.ResourceId;

            if (!PatchRules.IsPatchable(kind))
            {
                context.Block(
                    "patch_kind_invalid",
                    $"资源类型 {kind} 不接受字段补丁。",
                    kind,
                    resourceId);
                continue;
            }

            if (TryParse(patch.Patch) is not { } value)
            {
                context.Block("patch_invalid", $"{kind} {resourceId} 的补丁不是合法 JSON。", kind, resourceId);
                continue;
            }

            var index = context.Resources.FindIndex(x => x.Kind == kind && x.ResourceId == resourceId);

            if (index < 0)
            {
                // 受管对象本身编译失败时已有更具体的阻断；不重复报补丁目标缺失。
                if (!context.Blocking.Any(x => x.Kind == kind && x.ResourceId == resourceId))
                {
                    context.Block(
                        "patch_target_missing",
                        $"{kind} {resourceId} 的补丁找不到目标资源；请删除该补丁或恢复受管对象。",
                        kind,
                        resourceId);
                }

                continue;
            }

            if (!PatchRules.ValidateStructure(context, kind, resourceId, value)
                || !ValidatePlugins(context, kind, resourceId, value))
            {
                continue;
            }

            var resource = context.Resources[index];
            var merged = DeepMerge((JsonObject)resource.Body.DeepClone(), value);

            foreach (var path in CollectOverrides(resource.Body, value))
            {
                context.Warn($"补丁覆盖了 {kind} {resourceId} 的受管字段 {path}。");
            }

            var known = PatchRules.KnownKeysFor(kind);
            if (known is not null)
            {
                foreach (var key in value.Select(x => x.Key).Where(x => !known.Contains(x)))
                {
                    context.Warn(
                        $"补丁字段 {kind}.{key} 不在已知字段内；以发布预检的 schema 校验为准。");
                }
            }

            var normalized = (JsonObject)ResourceNormalizer.Normalize(merged);
            var hash = ResourceNormalizer.HashWithSecrets(normalized, resource.Secrets);
            context.Resources[index] = resource with { Body = normalized, Hash = hash };
        }
    }

    public static JsonObject DeepMerge(JsonObject body, JsonObject patch)
    {
        foreach (var pair in patch)
        {
            if (pair.Value is null)
            {
                body.Remove(pair.Key);
                continue;
            }

            if (pair.Value is JsonObject child
                && body[pair.Key] is JsonObject existing)
            {
                DeepMerge(existing, child);
                continue;
            }

            body[pair.Key] = pair.Value.DeepClone();
        }

        return body;
    }

    private static bool ValidatePlugins(
        CompileContext context,
        string kind,
        string resourceId,
        JsonObject patch)
    {
        if (patch["plugins"] is not JsonObject plugins)
        {
            return true;
        }

        foreach (var pair in plugins)
        {
            if (pair.Value is not JsonObject)
            {
                context.Block(
                    "patch_invalid",
                    $"补丁中的插件 {pair.Key} 配置必须是 JSON 对象。",
                    kind,
                    resourceId);
                return false;
            }

            if (PluginSupport.IsRejected(pair.Key, context.Input.UnsafePluginsEnabled))
            {
                context.Block(
                    "patch_plugin_rejected",
                    $"补丁中的插件 {pair.Key} 不在开放范围内。",
                    kind,
                    resourceId);
                return false;
            }

            if (PluginCatalog.Find(pair.Key) is null
                && !context.Input.PluginSchemas.ContainsKey(pair.Key)
                && !context.Input.StreamPluginSchemas.ContainsKey(pair.Key)
                && !PluginSupport.IsIdentityCovered(pair.Key))
            {
                context.Block(
                    "patch_plugin_unknown",
                    $"补丁中的插件 {pair.Key} 缺少 schema，无法确认密钥字段；请先探测插件目录。",
                    kind,
                    resourceId);
                return false;
            }

            if (PluginSupport.IsIdentityCovered(pair.Key)
                && GatewayIdentityModes.UsesCardo(context.Input.IdentityMode))
            {
                context.Warn(
                    $"补丁在 {kind} {resourceId} 上配置了身份覆盖插件 {pair.Key}；该路由会绕过 Cardo 身份链路。");
            }
        }

        return true;
    }

    private static IEnumerable<string> CollectOverrides(JsonNode body, JsonNode patch, string prefix = "")
    {
        if (patch is not JsonObject patchObject)
        {
            if (body is not null && prefix.Length > 0)
            {
                yield return prefix;
            }

            yield break;
        }

        var bodyObject = body as JsonObject;

        foreach (var pair in patchObject)
        {
            var path = prefix.Length == 0 ? pair.Key : $"{prefix}.{pair.Key}";
            JsonNode? existing = null;

            if (bodyObject is not null && bodyObject.TryGetPropertyValue(pair.Key, out var found))
            {
                existing = found;
            }

            if (pair.Value is JsonObject child && existing is JsonObject)
            {
                foreach (var nested in CollectOverrides(existing, child, path))
                {
                    yield return nested;
                }

                continue;
            }

            if (bodyObject?.ContainsKey(pair.Key) == true)
            {
                yield return path;
            }
        }
    }

    private static JsonObject? TryParse(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
