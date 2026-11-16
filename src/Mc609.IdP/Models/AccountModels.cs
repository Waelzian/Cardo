namespace Mc609.IdP.Models;

/// <summary>用户当前的授权聚合：一个客户端一组有效的授权范围。</summary>
public sealed record AccountAuthorizationSummary(
    Guid ClientId,
    string ClientKey,
    string DisplayName,
    bool Preauthorized,
    DateTimeOffset GrantedAt,
    IReadOnlyList<AccountAuthorizedScope> Scopes);

public sealed record AccountAuthorizedScope(
    string Name,
    string DisplayName,
    string Source,
    DateTimeOffset GrantedAt);
