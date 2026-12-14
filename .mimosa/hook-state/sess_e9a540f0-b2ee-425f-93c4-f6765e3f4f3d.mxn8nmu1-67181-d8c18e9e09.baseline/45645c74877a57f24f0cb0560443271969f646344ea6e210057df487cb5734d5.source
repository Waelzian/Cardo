using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 原生资源编译：限定 service/plugin_config/proto，强制 id 与所有权标签，
/// 校验插件安全与密钥路径，并把引用写成依赖。
/// </summary>
public static partial class NativeResourceCompiler
{
    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex ResourceIdPattern();

    public static bool IsValidResourceId(string resourceId) => ResourceIdPattern().IsMatch(resourceId);

    public static void CompileAll(CompileContext context)
    {
        var enabled = context.Input.NativeResources.Where(x => x.Enabled).ToList();

        if (!context.Input.NativeResourcesEnabled)
        {
            if (enabled.Count > 0 || context.Input.ResourcePatches.Count > 0)
            {
                context.Block(
                    "native_resources_disabled",
                    "该部署存在原生资源或字段补丁，但高级模式开关未开启；请开启开关或清空后重试。");
            }

            return;
        }

        foreach (var native in enabled
                     .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                     .ThenBy(x => x.ResourceId, StringComparer.Ordinal))
        {
            Compile(context, native);
        }
    }

    private static void Compile(CompileContext context, GatewayNativeResource native)
    {
        var kind = native.Kind;
        var resourceId = native.ResourceId;

        if (!NativeResourceKinds.IsValid(kind))
        {
            context.Block(
                "native_resource_invalid",
                $"原生资源类型 {kind} 不受支持；当前只允许 service、plugin_config、proto。",
                kind,
                resourceId);
            return;
        }

        if (!ResourceIdPattern().IsMatch(resourceId))
        {
            context.Block(
                "native_resource_invalid",
                $"原生资源 ID {resourceId} 不合法；只允许字母、数字、点、下划线和连字符，最长 64 字符。",
                kind,
                resourceId);
            return;
        }

        if (context.Resources.Any(x => x.Kind == kind && x.ResourceId == resourceId))
        {
            context.Block(
                "native_resource_conflict",
                $"{kind} {resourceId} 同时被受管模型与原生资源占用；同一资源只能有一个来源。",
                kind,
                resourceId);
            return;
        }

        if (ParseBody(native.Body) is not { } body)
        {
            context.Block(
                "native_resource_invalid",
                $"原生资源 {kind} {resourceId} 的正文不是合法 JSON 对象。",
                kind,
                resourceId);
            return;
        }

        body["id"] = resourceId;
        MergeLabels(body, context.Input.DeploymentId);

        if (ContainsScript(body))
        {
            context.Block(
                "native_script_rejected",
                $"原生资源 {kind} {resourceId} 不能包含 script、script_id 或 filter_func；任意 Lua 不由高级模式开放。",
                kind,
                resourceId);
            return;
        }

        if (!ValidatePlugins(context, kind, resourceId, body))
        {
            return;
        }

        var secrets = BuildSecrets(context, native, body);
        var dependencies = DeriveDependencies(body);

        context.Add(kind, resourceId, body, secrets, dependencies);
    }

    private static void MergeLabels(JsonObject body, Guid deploymentId)
    {
        if (body["labels"] is not JsonObject labels)
        {
            labels = new JsonObject();
            body["labels"] = labels;
        }

        labels[GatewayLabels.ManagedBy] = GatewayLabels.ManagedByValue;
        labels[GatewayLabels.Deployment] = deploymentId.ToString();
        labels[GatewayLabels.Owner] = GatewayLabels.OwnerNativeValue;
    }

    private static bool ContainsScript(JsonObject body)
        => body.ContainsKey("script")
           || body.ContainsKey("script_id")
           || body.ContainsKey("filter_func");

    private static bool ValidatePlugins(
        CompileContext context,
        string kind,
        string resourceId,
        JsonObject body)
    {
        if (body["plugins"] is not JsonObject plugins)
        {
            return true;
        }

        foreach (var pair in plugins)
        {
            if (pair.Value is not JsonObject)
            {
                context.Block(
                    "native_resource_invalid",
                    $"原生资源 {kind} {resourceId} 的插件 {pair.Key} 配置必须是 JSON 对象。",
                    kind,
                    resourceId);
                return false;
            }

            if (PluginSupport.IsRejected(pair.Key, context.Input.UnsafePluginsEnabled))
            {
                context.Block(
                    "native_plugin_rejected",
                    $"原生资源 {kind} {resourceId} 使用了不在开放范围内的插件 {pair.Key}。",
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
                    "native_plugin_unknown",
                    $"原生资源 {kind} {resourceId} 的插件 {pair.Key} 缺少 schema，无法确认密钥字段；请先探测插件目录。",
                    kind,
                    resourceId);
                return false;
            }

            if (PluginSupport.IsIdentityCovered(pair.Key)
                && GatewayIdentityModes.UsesCardo(context.Input.IdentityMode))
            {
                context.Warn(
                    $"原生资源 {kind} {resourceId} 配置了身份覆盖插件 {pair.Key}；该资源会绕过 Cardo 身份链路。");
            }
        }

        return true;
    }

    private static IReadOnlyList<CompiledSecret> BuildSecrets(
        CompileContext context,
        GatewayNativeResource native,
        JsonObject body)
    {
        var secrets = new List<CompiledSecret>();
        var values = context.Input.NativeSecrets.GetValueOrDefault(native.Id) ?? [];

        foreach (var secret in values)
        {
            // 字段已被用户移除时不再复活它；密文行由保存接口清理。
            if (SecretPaths.Read(body, secret.FieldPath) is null)
            {
                continue;
            }

            SecretPaths.Set(body, secret.FieldPath, SecretMarker.Generic);
            secrets.Add(new CompiledSecret(
                native.Kind,
                native.ResourceId,
                secret.FieldPath,
                secret.Value));
        }

        return secrets;
    }

    public static IReadOnlyList<ResourceDependency> DeriveDependencies(JsonObject body)
    {
        var dependencies = new List<ResourceDependency>();
        AddReference(dependencies, body, "upstream_id", SnapshotResourceKinds.Upstream);
        AddReference(dependencies, body, "service_id", SnapshotResourceKinds.Service);
        AddReference(dependencies, body, "plugin_config_id", SnapshotResourceKinds.PluginConfig);

        foreach (var protoId in FindProtoIds(body))
        {
            dependencies.Add(new ResourceDependency(SnapshotResourceKinds.Proto, protoId));
        }

        return dependencies
            .Distinct()
            .ToList();
    }

    private static IEnumerable<string> FindProtoIds(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            foreach (var pair in obj)
            {
                if (pair.Key == "proto_id"
                    && pair.Value is JsonValue value
                    && value.TryGetValue<string>(out var protoId)
                    && !string.IsNullOrWhiteSpace(protoId))
                {
                    yield return protoId;
                }

                if (pair.Value is not null)
                {
                    foreach (var nested in FindProtoIds(pair.Value))
                    {
                        yield return nested;
                    }
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array.Where(x => x is not null))
            {
                foreach (var nested in FindProtoIds(item!))
                {
                    yield return nested;
                }
            }
        }
    }

    private static void AddReference(
        List<ResourceDependency> dependencies,
        JsonObject body,
        string property,
        string kind)
    {
        if (body[property] is JsonValue value
            && value.TryGetValue<string>(out var id)
            && !string.IsNullOrWhiteSpace(id))
        {
            dependencies.Add(new ResourceDependency(kind, id));
        }
    }

    private static JsonObject? ParseBody(string json)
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
