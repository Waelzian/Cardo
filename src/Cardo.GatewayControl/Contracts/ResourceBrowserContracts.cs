using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record GatewayObservedResourceItem(
    string Kind,
    string ResourceId,
    bool Managed,
    string Type,
    string? Name,
    string Hash,
    long? ModifiedIndex,
    DateTimeOffset ObservedAt);

public sealed record GatewayResourceListResponse(
    IReadOnlyList<GatewayObservedResourceItem> Items,
    int Total,
    DateTimeOffset? ObservedAt);

public sealed record GatewayResourceDetailResponse(
    string Kind,
    string ResourceId,
    bool Managed,
    JsonNode? Observed,
    JsonNode? Expected,
    long? ModifiedIndex,
    DateTimeOffset? ObservedAt);

public sealed record ResourceRefreshResponse(int Count, DateTimeOffset RefreshedAt);
