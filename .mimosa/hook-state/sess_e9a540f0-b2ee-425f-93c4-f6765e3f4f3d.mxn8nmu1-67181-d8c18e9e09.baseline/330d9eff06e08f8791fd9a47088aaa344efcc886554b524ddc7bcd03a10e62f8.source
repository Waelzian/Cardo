using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>原生资源的入参校验与系统字段处理。</summary>
public static class NativeResourceRules
{
    public const int MaxBodyLength = 512_000;

    public static (string Kind, string ResourceId) ValidateIdentity(string? kind, string? resourceId)
    {
        var normalizedKind = kind?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!NativeResourceKinds.IsValid(normalizedKind))
        {
            throw BusinessErrorException.Invalid(
                "native_resource_invalid",
                "原生资源类型只能是 service、plugin_config 或 proto。");
        }

        var normalizedId = resourceId?.Trim() ?? string.Empty;

        if (!Compilation.NativeResourceCompiler.IsValidResourceId(normalizedId))
        {
            throw BusinessErrorException.Invalid(
                "native_resource_invalid",
                "资源 ID 只允许字母、数字、点、下划线和连字符，最长 64 字符。");
        }

        return (normalizedKind, normalizedId);
    }

    public static JsonObject RequireBody(JsonNode? node)
    {
        if (node is not JsonObject body)
        {
            throw BusinessErrorException.Invalid("native_resource_invalid", "body 必须是 JSON 对象。");
        }

        if (body.ToJsonString().Length > MaxBodyLength)
        {
            throw BusinessErrorException.Invalid(
                "native_resource_invalid",
                $"body 超过 {MaxBodyLength} 字符上限。");
        }

        return (JsonObject)body.DeepClone();
    }

    public static JsonObject BuildProbe(JsonObject body, string resourceId, Guid deploymentId)
    {
        var probe = (JsonObject)body.DeepClone();
        probe["id"] = resourceId;

        if (probe["labels"] is not JsonObject labels)
        {
            labels = new JsonObject();
            probe["labels"] = labels;
        }

        labels[Compilation.GatewayLabels.ManagedBy] = Compilation.GatewayLabels.ManagedByValue;
        labels[Compilation.GatewayLabels.Deployment] = deploymentId.ToString();
        labels[Compilation.GatewayLabels.Owner] = Compilation.GatewayLabels.OwnerNativeValue;
        return probe;
    }

    public static JsonObject StripSystemFields(JsonObject live)
    {
        var body = (JsonObject)live.DeepClone();
        body.Remove("id");
        body.Remove("create_time");
        body.Remove("update_time");
        return body;
    }

    /// <summary>导入时拒绝其他部署的受管资源，并去掉本系统标签。</summary>
    public static void ValidateForeignLabels(JsonObject body, Guid deploymentId)
    {
        if (body["labels"] is not JsonObject labels)
        {
            return;
        }

        var managedBy = labels[Compilation.GatewayLabels.ManagedBy]?.GetValue<string>();
        var ownerDeployment = labels[Compilation.GatewayLabels.Deployment]?.GetValue<string>();

        if (managedBy == Compilation.GatewayLabels.ManagedByValue
            && ownerDeployment is not null
            && ownerDeployment != deploymentId.ToString())
        {
            throw BusinessErrorException.Conflict(
                "native_resource_foreign",
                $"该资源属于部署 {ownerDeployment}，不能导入到当前部署。");
        }

        labels.Remove(Compilation.GatewayLabels.ManagedBy);
        labels.Remove(Compilation.GatewayLabels.Deployment);
        labels.Remove(Compilation.GatewayLabels.Owner);

        if (labels.Count == 0)
        {
            body.Remove("labels");
        }
    }
}
