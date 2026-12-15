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
    private async Task<OidcClient> LoadAsync(Guid id, bool tracking, CancellationToken cancellationToken)
    {
        var query = db.OidcClients
            .Include(x => x.RedirectUris)
            .Include(x => x.Secrets)
            .Include(x => x.AllowedResources).ThenInclude(x => x.Resource)
            .Include(x => x.AllowedScopes).ThenInclude(x => x.Scope).ThenInclude(x => x!.Resource)
            .AsQueryable();

        if (!tracking)
        {
            query = query.AsNoTracking();
        }

        return await query.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
               ?? throw BusinessErrorException.NotFound("客户端");
    }

    private async Task<(IReadOnlyList<OidcResource> Resources, IReadOnlyList<OidcScope> Scopes)> ValidateAllowedAsync(
        IReadOnlyCollection<Guid> resourceIds,
        IReadOnlyCollection<Guid> scopeIds,
        bool allowOfflineAccess,
        string clientType,
        CancellationToken cancellationToken,
        bool allowDisabledExisting = false,
        IReadOnlySet<Guid>? existingResourceIds = null)
    {
        var wantedResources = resourceIds.Distinct().ToList();
        var resources = await db.OidcResources
            .Where(x => wantedResources.Contains(x.Id))
            .ToListAsync(cancellationToken);

        if (resources.Count != wantedResources.Count)
        {
            throw BusinessErrorException.Invalid("unknown_resource", "包含不存在的资源。");
        }

        if (resources.Any(x => !x.Enabled
                               && !(allowDisabledExisting
                                    && existingResourceIds?.Contains(x.Id) == true)))
        {
            throw BusinessErrorException.Invalid("resource_disabled", "不能给客户端绑定已停用的资源。");
        }

        var wantedScopes = scopeIds.Distinct().ToList();
        var scopes = await db.OidcScopes
            .Where(x => wantedScopes.Contains(x.Id))
            .ToListAsync(cancellationToken);

        if (scopes.Count != wantedScopes.Count)
        {
            throw BusinessErrorException.Invalid("unknown_scope", "包含不存在的 Scope。");
        }

        var offline = await db.OidcScopes
            .FirstOrDefaultAsync(x => x.Name == CardoScopes.OfflineAccess, cancellationToken);

        if (offline is not null)
        {
            scopes.RemoveAll(x => x.Id == offline.Id);

            if (allowOfflineAccess && OidcClientTypes.AllowsRefreshToken(clientType))
            {
                scopes.Add(offline);
            }
        }

        if (scopes.Any(x => string.Equals(x.Name, CardoScopes.Panel, StringComparison.Ordinal)))
        {
            throw BusinessErrorException.Invalid(
                "reserved_scope",
                "cardo.panel 是系统保留 Scope，只能由首方面板客户端使用。");
        }

        foreach (var scope in scopes.Where(x => x.ResourceId is not null))
        {
            if (!wantedResources.Contains(scope.ResourceId!.Value))
            {
                throw BusinessErrorException.Invalid(
                    "scope_resource_mismatch",
                    $"Scope {scope.Name} 属于未选择的资源。");
            }
        }

        return (resources, scopes);
    }

    private static void AddRedirectUris(
        OidcClient client,
        IReadOnlyList<string> redirectUris,
        IReadOnlyList<string> postLogoutUris,
        DateTimeOffset now)
    {
        foreach (var uri in Distinct(redirectUris))
        {
            client.RedirectUris.Add(new OidcClientRedirectUri
            {
                Id = Guid.CreateVersion7(),
                ClientId = client.Id,
                Uri = uri,
                Kind = OidcRedirectUriKinds.Redirect,
                CreatedAt = now,
            });
        }

        foreach (var uri in Distinct(postLogoutUris))
        {
            client.RedirectUris.Add(new OidcClientRedirectUri
            {
                Id = Guid.CreateVersion7(),
                ClientId = client.Id,
                Uri = uri,
                Kind = OidcRedirectUriKinds.PostLogout,
                CreatedAt = now,
            });
        }
    }

    private void SyncRedirectUris(
        OidcClient client,
        IReadOnlyList<string> redirectUris,
        IReadOnlyList<string> postLogoutUris,
        DateTimeOffset now)
    {
        var desired = Distinct(redirectUris)
            .Select(x => (Uri: x, Kind: OidcRedirectUriKinds.Redirect))
            .Concat(Distinct(postLogoutUris)
                .Select(x => (Uri: x, Kind: OidcRedirectUriKinds.PostLogout)))
            .ToList();

        var toRemove = client.RedirectUris
            .Where(current => !desired.Any(x => x.Uri == current.Uri && x.Kind == current.Kind))
            .ToList();

        db.OidcClientRedirectUris.RemoveRange(toRemove);

        foreach (var item in desired.Where(x => !client.RedirectUris.Any(c => c.Uri == x.Uri && c.Kind == x.Kind)))
        {
            db.OidcClientRedirectUris.Add(new OidcClientRedirectUri
            {
                Id = Guid.CreateVersion7(),
                ClientId = client.Id,
                Uri = item.Uri,
                Kind = item.Kind,
                CreatedAt = now,
            });
        }
    }

    private static void AddAllowed(
        OidcClient client,
        IReadOnlyList<OidcResource> resources,
        IReadOnlyList<OidcScope> scopes,
        DateTimeOffset now)
    {
        foreach (var resource in resources)
        {
            client.AllowedResources.Add(new OidcClientAllowedResource
            {
                ClientId = client.Id,
                ResourceId = resource.Id,
                CreatedAt = now,
            });
        }

        foreach (var scope in scopes)
        {
            client.AllowedScopes.Add(new OidcClientAllowedScope
            {
                ClientId = client.Id,
                ScopeId = scope.Id,
                CreatedAt = now,
            });
        }
    }

    private void SyncAllowed(
        OidcClient client,
        IReadOnlyList<OidcResource> resources,
        IReadOnlyList<OidcScope> scopes,
        DateTimeOffset now)
    {
        var wantedResourceIds = resources.Select(x => x.Id).ToHashSet();
        var wantedScopeIds = scopes.Select(x => x.Id).ToHashSet();

        db.OidcClientAllowedResources.RemoveRange(
            client.AllowedResources.Where(x => !wantedResourceIds.Contains(x.ResourceId)));
        db.OidcClientAllowedScopes.RemoveRange(
            client.AllowedScopes.Where(x => !wantedScopeIds.Contains(x.ScopeId)));

        foreach (var resource in resources.Where(x => client.AllowedResources.All(a => a.ResourceId != x.Id)))
        {
            db.OidcClientAllowedResources.Add(new OidcClientAllowedResource
            {
                ClientId = client.Id,
                ResourceId = resource.Id,
                CreatedAt = now,
            });
        }

        foreach (var scope in scopes.Where(x => client.AllowedScopes.All(a => a.ScopeId != x.Id)))
        {
            db.OidcClientAllowedScopes.Add(new OidcClientAllowedScope
            {
                ClientId = client.Id,
                ScopeId = scope.Id,
                CreatedAt = now,
            });
        }
    }
}
