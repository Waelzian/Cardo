using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record RoutePathRequest(string Value, string Type);

public sealed record RouteConditionRequest(
    string Subject,
    string Operator,
    IReadOnlyList<string>? Values);

public sealed record TrafficSplitTargetRequest(Guid ClusterId, int Weight);

public sealed record TrafficSplitRuleRequest(
    IReadOnlyList<RouteConditionRequest>? Conditions,
    IReadOnlyList<TrafficSplitTargetRequest>? Targets);

public sealed record TrafficSplitRequest(IReadOnlyList<TrafficSplitRuleRequest>? Rules);

public sealed record ConsumerBindingRequest(
    string Mode,
    IReadOnlyList<Guid>? ConsumerIds,
    Guid? ConsumerGroupId);

public sealed record ConsumerBindingResponse(
    IReadOnlyList<Guid> ConsumerIds,
    string? ConsumerGroupId,
    IReadOnlyList<string> ConsumerNames,
    string? ConsumerGroupName);

public sealed record RouteResponse(
    Guid Id,
    Guid DeploymentId,
    Guid ApplicationId,
    string ApplicationName,
    string Kind,
    string Name,
    string? Description,
    IReadOnlyList<string> Hosts,
    IReadOnlyList<RoutePathRequest> Paths,
    IReadOnlyList<RouteConditionRequest> Vars,
    IReadOnlyList<string> RemoteAddrs,
    IReadOnlyList<string> Methods,
    IReadOnlyDictionary<string, IReadOnlyList<string>> MethodScopes,
    int Priority,
    bool EnableWebsocket,
    string Protection,
    Guid? UpstreamClusterId,
    string UpstreamClusterName,
    TrafficSplitRequest TrafficSplit,
    ConsumerBindingResponse? ConsumerBinding,
    string? ServerAddr,
    int? ServerPort,
    string? RemoteAddr,
    string? Sni,
    IReadOnlyList<string> Snis,
    bool TlsPassthrough,
    JsonObject Plugins,
    bool Enabled,
    IReadOnlyList<string> Warnings,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record RouteUpsertRequest(
    string? Kind,
    Guid ApplicationId,
    string Name,
    string? Description,
    IReadOnlyList<string>? Hosts,
    IReadOnlyList<RoutePathRequest>? Paths,
    IReadOnlyList<RouteConditionRequest>? Vars,
    IReadOnlyList<string>? RemoteAddrs,
    IReadOnlyList<string>? Methods,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? MethodScopes,
    int Priority,
    bool EnableWebsocket,
    string Protection,
    Guid? UpstreamClusterId,
    TrafficSplitRequest? TrafficSplit,
    ConsumerBindingRequest? ConsumerBinding,
    string? ServerAddr,
    int? ServerPort,
    string? RemoteAddr,
    string? Sni,
    IReadOnlyList<string>? Snis,
    bool TlsPassthrough,
    JsonObject? Plugins,
    IReadOnlyList<string>? ClearPluginSecrets,
    bool Enabled);

public sealed record UpdateRouteRequest(
    RouteUpsertRequest Route,
    string Version);
