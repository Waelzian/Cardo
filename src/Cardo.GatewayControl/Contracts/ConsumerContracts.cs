using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record ConsumerResponse(
    Guid Id,
    Guid DeploymentId,
    string Username,
    string DisplayName,
    bool Enabled,
    Guid? ConsumerGroupId,
    string? ConsumerGroupName,
    int CredentialCount,
    int BindingCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record CreateConsumerRequest(
    string Username,
    string DisplayName,
    bool Enabled,
    Guid? ConsumerGroupId);

public sealed record UpdateConsumerRequest(
    string DisplayName,
    bool Enabled,
    Guid? ConsumerGroupId,
    string Version);

public sealed record ConsumerCredentialResponse(
    Guid Id,
    Guid ConsumerId,
    string? Name,
    string KeyPrefix,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record CreateCredentialRequest(
    string? Name,
    DateTimeOffset? ExpiresAt,
    string? Key);

public sealed record CreateCredentialResponse(
    ConsumerCredentialResponse Credential,
    string Key);

public sealed record ConsumerGroupResponse(
    Guid Id,
    Guid DeploymentId,
    string Name,
    string? Description,
    JsonObject Plugins,
    bool Enabled,
    int ConsumerCount,
    int BindingCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record ConsumerGroupUpsertRequest(
    string Name,
    string? Description,
    JsonObject? Plugins,
    bool Enabled,
    IReadOnlyList<string>? ClearPluginSecrets = null);

public sealed record UpdateConsumerGroupRequest(
    ConsumerGroupUpsertRequest Group,
    string Version);
