namespace Cardo.Identity.Models;

/// <summary>用户当前的授权聚合：客户端 + 资源（平台级为空）一组有效的授权范围。</summary>
public sealed record AccountAuthorizationSummary(
    Guid ClientId,
    string ClientKey,
    string DisplayName,
    Guid? ResourceId,
    string? ResourceIdentifier,
    string? ResourceDisplayName,
    bool Preauthorized,
    DateTimeOffset GrantedAt,
    IReadOnlyList<AccountAuthorizedScope> Scopes);

public sealed record AccountAuthorizedScope(
    string Name,
    string DisplayName,
    string Source,
    DateTimeOffset GrantedAt);
