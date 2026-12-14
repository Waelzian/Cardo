using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record GlobalPluginResponse(
    Guid DeploymentId,
    JsonObject Plugins,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record GlobalPluginUpsertRequest(
    JsonObject? Plugins,
    string? Version,
    IReadOnlyList<string>? ClearPluginSecrets = null);
