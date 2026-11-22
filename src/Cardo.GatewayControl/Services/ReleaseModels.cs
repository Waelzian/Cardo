using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Services;

/// <summary>执行器加载后的期望资源，kind 使用 upstream/route（不含复数）。</summary>
public sealed record DesiredResource(string Kind, string ResourceId, JsonNode Body, string Hash);

public sealed record VerifyOutcome(
    bool Success,
    Dictionary<string, JsonNode> LiveBodies,
    string? Error);
