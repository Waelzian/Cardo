using System.Text.Json.Nodes;
using Cardo.GatewayControl.Compilation;

namespace Cardo.GatewayControl.Services;

/// <summary>执行器加载后的期望资源；Body 为脱敏体，Secrets 只在 apply/验证时合并。</summary>
public sealed record DesiredResource(
    string Kind,
    string ResourceId,
    JsonNode Body,
    string Hash,
    IReadOnlyList<CompiledSecret> Secrets)
{
    public JsonObject RuntimeBody()
    {
        var body = (JsonObject)Body.DeepClone();

        foreach (var secret in Secrets)
        {
            SecretPaths.Set(body, secret.FieldPath, secret.Value);
        }

        return body;
    }
}

public sealed record VerifyOutcome(
    bool Success,
    Dictionary<string, JsonNode> LiveBodies,
    string? Error);
