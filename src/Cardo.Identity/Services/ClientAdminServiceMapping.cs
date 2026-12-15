using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Identity.Services;

public sealed partial class ClientAdminService
{
    private static ClientSummary ToSummary(OidcClient client)
        => new(
            client.Id,
            client.ClientId,
            client.DisplayName,
            client.Type,
            client.Enabled,
            client.IsSystem,
            client.ConsentMode,
            client.AllowOfflineAccess,
            OidcClientTypes.GrantTypes(client.Type),
            client.CreatedAt,
            client.UpdatedAt);

    private static ClientDetail ToDetail(OidcClient client)
        => new(
            ToSummary(client),
            client.Description,
            client.RedirectUris
                .Where(x => x.Kind == OidcRedirectUriKinds.Redirect)
                .OrderBy(x => x.Uri)
                .Select(x => x.Uri)
                .ToList(),
            client.RedirectUris
                .Where(x => x.Kind == OidcRedirectUriKinds.PostLogout)
                .OrderBy(x => x.Uri)
                .Select(x => x.Uri)
                .ToList(),
            client.Secrets
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => new ClientSecretInfo(x.Id, x.Hint, x.CreatedAt, x.ExpiresAt, x.RevokedAt))
                .ToList(),
            client.AllowedResources
                .Where(x => x.Resource is not null)
                .OrderBy(x => x.Resource!.Identifier)
                .Select(x => new ClientResourceInfo(
                    x.Resource!.Id,
                    x.Resource.Identifier,
                    x.Resource.DisplayName,
                    x.Resource.Enabled))
                .ToList(),
            client.AllowedScopes
                .Where(x => x.Scope is not null)
                .OrderBy(x => x.Scope!.Name)
                .Select(x => new ClientScopeInfo(
                    x.Scope!.Id,
                    x.Scope.Name,
                    x.Scope.DisplayName,
                    x.Scope.Description,
                    x.Scope.ResourceId,
                    x.Scope.Resource?.Identifier,
                    x.Scope.Resource?.DisplayName,
                    x.Scope.IsBuiltin))
                .ToList(),
            client.AccessTokenLifetimeSeconds,
            client.IdTokenLifetimeSeconds,
            client.RefreshTokenLifetimeDays,
            BuildWarnings(client));

    /// <summary>
    /// 保存与读取时都给出警示：绑定了资源却没有任何该资源下的业务 Scope，
    /// 令牌无法携带业务授权。平台 Scope 不计入业务 Scope。
    /// </summary>
    private static IReadOnlyList<string> BuildWarnings(OidcClient client)
    {
        var resourceIdsWithScopes = client.AllowedScopes
            .Where(x => x.Scope?.ResourceId is not null)
            .Select(x => x.Scope!.ResourceId!.Value)
            .ToHashSet();

        return client.AllowedResources
            .Where(x => x.Resource is not null && !resourceIdsWithScopes.Contains(x.ResourceId))
            .OrderBy(x => x.Resource!.Identifier)
            .Select(x => $"资源「{x.Resource!.DisplayName}」未授权任何业务 Scope，令牌无法获得该资源的业务权限。")
            .ToList();
    }

    private static List<string> Distinct(IReadOnlyList<string> values)
        => values
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static string? Clean(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
