using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 编译期引用校验：原生/补丁引入的 upstream_id、service_id、plugin_config_id、
/// proto_id 必须指向本部署的期望资源；grpc-transcode 还要求 gRPC 上游。
/// APISIX 只在写路由时校验前两类引用，proto_id 完全不校验，因此必须在这里挡住。
/// </summary>
public static class GatewayReferenceValidator
{
    public static void Validate(CompileContext context)
    {
        var keys = context.Resources
            .Select(x => (x.Kind, x.ResourceId))
            .ToHashSet();

        foreach (var resource in context.Resources)
        {
            CheckReference(context, keys, resource, "upstream_id", SnapshotResourceKinds.Upstream);
            CheckReference(context, keys, resource, "service_id", SnapshotResourceKinds.Service);
            CheckReference(context, keys, resource, "plugin_config_id", SnapshotResourceKinds.PluginConfig);
            CheckGrpcTranscode(context, keys, resource);
        }
    }

    private static void CheckReference(
        CompileContext context,
        HashSet<(string Kind, string ResourceId)> keys,
        CompiledResource resource,
        string property,
        string targetKind)
    {
        if (resource.Body[property] is not JsonValue value
            || !value.TryGetValue<string>(out var id)
            || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        if (!keys.Contains((targetKind, id)))
        {
            context.Block(
                "native_reference_missing",
                $"{resource.Kind} {resource.ResourceId} 引用的 {targetKind} {id} 不在本部署的期望资源内。",
                resource.Kind,
                resource.ResourceId);
        }
    }

    private static void CheckGrpcTranscode(
        CompileContext context,
        HashSet<(string Kind, string ResourceId)> keys,
        CompiledResource resource)
    {
        if (resource.Body["plugins"] is not JsonObject plugins
            || plugins["grpc-transcode"] is not JsonObject transcode)
        {
            return;
        }

        var protoId = transcode["proto_id"]?.GetValue<string>();

        if (string.IsNullOrWhiteSpace(protoId) || !keys.Contains((SnapshotResourceKinds.Proto, protoId)))
        {
            context.Block(
                "grpc_transcode_proto_missing",
                $"{resource.Kind} {resource.ResourceId} 的 grpc-transcode 引用的 proto {protoId ?? "(空)"} 不存在。",
                resource.Kind,
                resource.ResourceId);
            return;
        }

        if (resource.Kind is not (SnapshotResourceKinds.Route or SnapshotResourceKinds.StreamRoute))
        {
            return;
        }

        var upstreamId = resource.Body["upstream_id"]?.GetValue<string>();

        if (upstreamId is null)
        {
            return;
        }

        var scheme = context.Resources
            .FirstOrDefault(x => x.Kind == SnapshotResourceKinds.Upstream && x.ResourceId == upstreamId)
            ?.Body["scheme"]
            ?.GetValue<string>();

        if (scheme is not ("grpc" or "grpcs"))
        {
            context.Block(
                "grpc_transcode_requires_grpc",
                $"{resource.Kind} {resource.ResourceId} 使用 grpc-transcode，但上游 {upstreamId} 的 scheme 是 {scheme ?? "(空)"}；只能是 grpc 或 grpcs。",
                resource.Kind,
                resource.ResourceId);
        }
    }
}
