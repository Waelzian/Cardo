using Cardo.Identity.Contracts;
using Cardo.Identity.Models;

namespace Cardo.Identity.Endpoints;

/// <summary>OIDC 管理响应的集中映射。</summary>
internal static class OidcAdminContractMapper
{
    public static ClientSummaryResponse ToResponse(ClientSummary client)
        => new(
            client.Id,
            client.ClientId,
            client.DisplayName,
            client.Type,
            client.Enabled,
            client.IsSystem,
            client.ConsentMode,
            client.AllowOfflineAccess,
            client.GrantTypes,
            client.CreatedAt,
            client.UpdatedAt);

    public static ClientDetailResponse ToResponse(ClientDetail client)
        => new(
            ToResponse(client.Summary),
            client.Description,
            client.RedirectUris,
            client.PostLogoutRedirectUris,
            client.Secrets.Select(ToResponse).ToList(),
            client.AllowedResources
                .Select(x => new ClientResourceRef(x.Id, x.Identifier, x.DisplayName, x.Enabled))
                .ToList(),
            client.AllowedScopes
                .Select(x => new ClientScopeRef(
                    x.Id,
                    x.Name,
                    x.DisplayName,
                    x.Description,
                    x.ResourceId,
                    x.ResourceIdentifier,
                    x.ResourceDisplayName,
                    x.IsBuiltin))
                .ToList(),
            client.AccessTokenLifetimeSeconds,
            client.IdTokenLifetimeSeconds,
            client.RefreshTokenLifetimeDays,
            client.Warnings);

    public static ClientSecretResponse ToResponse(ClientSecretInfo secret)
        => new(secret.Id, secret.Hint, secret.CreatedAt, secret.ExpiresAt, secret.RevokedAt);

    public static ScopeResponse ToResponse(ScopeInfo scope)
        => new(
            scope.Id,
            scope.Name,
            scope.DisplayName,
            scope.Description,
            scope.IsBuiltin,
            scope.ResourceId,
            scope.ClientCount,
            scope.CreatedAt);

    public static ResourceSummaryResponse ToResponse(ResourceSummary resource)
        => new(
            resource.Id,
            resource.Identifier,
            resource.DisplayName,
            resource.Enabled,
            resource.ScopeCount,
            resource.ClientCount,
            resource.CreatedAt,
            resource.UpdatedAt);

    public static ResourceDetailResponse ToResponse(ResourceDetail resource)
        => new(
            ToResponse(resource.Summary),
            resource.Description,
            resource.AccessTokenLifetimeSeconds,
            resource.IncludeEmailClaim,
            resource.IncludeGroupsClaim,
            resource.Scopes.Select(ToResponse).ToList());

    public static SigningKeyResponse ToResponse(SigningKeyInfo key)
        => new(
            key.Kid,
            key.Algorithm,
            key.Status,
            key.CreatedAt,
            key.ActivatedAt,
            key.RetireAt,
            key.RetiredAt);
}
