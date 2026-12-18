using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

public sealed partial class IdpPanelClientService
{
    private static OidcClient CreateClient(
        string clientId,
        string secret,
        string redirectUri,
        string postLogoutUri,
        Guid? actorId,
        DateTimeOffset now)
    {
        var client = new OidcClient
        {
            Id = Guid.CreateVersion7(),
            ClientId = clientId,
            DisplayName = "Cardo Control Plane",
            Description = "Cardo 控制面板；首方 OIDC 客户端，由控制面注册。",
            Type = OidcClientTypes.Web,
            Enabled = true,
            IsSystem = true,
            ConsentMode = OidcConsentModes.Preauthorized,
            AllowOfflineAccess = true,
            CreatedAt = now,
            UpdatedAt = now,
        };

        client.RedirectUris.Add(new OidcClientRedirectUri
        {
            Id = Guid.CreateVersion7(),
            ClientId = client.Id,
            Uri = redirectUri,
            Kind = OidcRedirectUriKinds.Redirect,
            CreatedAt = now,
        });

        client.RedirectUris.Add(new OidcClientRedirectUri
        {
            Id = Guid.CreateVersion7(),
            ClientId = client.Id,
            Uri = postLogoutUri,
            Kind = OidcRedirectUriKinds.PostLogout,
            CreatedAt = now,
        });

        client.Secrets.Add(CreateSecret(SecureTokens.Hash(secret), secret, actorId, now));
        return client;
    }

    private static OidcClientSecret CreateSecret(
        string secretHash,
        string secret,
        Guid? actorId,
        DateTimeOffset now)
        => new()
        {
            Id = Guid.CreateVersion7(),
            SecretHash = secretHash,
            Hint = OidcTokenGenerator.SecretHint(secret),
            CreatedAt = now,
            CreatedBy = actorId,
        };

    /// <summary>
    /// 面板客户的回调由控制面配置唯一决定；同步时替换这两类回调，
    /// 避免改端口/域名后旧地址继续留在授权列表里。
    /// </summary>
    private void SyncRedirectUris(
        OidcClient client,
        string redirectUri,
        string postLogoutUri,
        DateTimeOffset now)
    {
        var desired = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OidcRedirectUriKinds.Redirect] = redirectUri,
            [OidcRedirectUriKinds.PostLogout] = postLogoutUri,
        };

        var stale = client.RedirectUris
            .Where(x => desired.ContainsKey(x.Kind)
                        && !string.Equals(desired[x.Kind], x.Uri, StringComparison.Ordinal))
            .ToList();

        foreach (var row in stale)
        {
            db.OidcClientRedirectUris.Remove(row);
        }

        foreach (var (kind, uri) in desired)
        {
            if (client.RedirectUris.Any(x => x.Kind == kind && string.Equals(x.Uri, uri, StringComparison.Ordinal)))
            {
                continue;
            }

            client.RedirectUris.Add(new OidcClientRedirectUri
            {
                Id = Guid.CreateVersion7(),
                ClientId = client.Id,
                Uri = uri,
                Kind = kind,
                CreatedAt = now,
            });
        }
    }

    private async Task EnsureScopesAsync(OidcClient client, CancellationToken cancellationToken)
    {
        var scopeIds = await db.OidcScopes
            .Where(x => PanelScopes.Contains(x.Name))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var stale = client.AllowedScopes
            .Where(x => !scopeIds.Contains(x.ScopeId))
            .ToList();
        foreach (var row in stale)
        {
            db.OidcClientAllowedScopes.Remove(row);
        }

        var existingScopeIds = client.AllowedScopes.Select(x => x.ScopeId).ToHashSet();
        foreach (var scopeId in scopeIds.Where(x => !existingScopeIds.Contains(x)))
        {
            client.AllowedScopes.Add(new OidcClientAllowedScope
            {
                ClientId = client.Id,
                ScopeId = scopeId,
                CreatedAt = clock.UtcNow,
            });
        }
    }

    private static string RequireClientId(string? value)
    {
        var clientId = value?.Trim() ?? string.Empty;

        if (clientId.Length is 0 or > 100)
        {
            throw BusinessErrorException.Invalid(
                "panel_client_invalid",
                "面板 OIDC 客户端 ID 不能为空且不能超过 100 个字符。");
        }

        return clientId;
    }

    private static string RequireSecret(string? value)
    {
        var secret = value ?? string.Empty;

        if (secret.Length < 32)
        {
            throw BusinessErrorException.Invalid(
                "panel_client_secret_invalid",
                "面板 OIDC 客户端密钥不能少于 32 个字符。");
        }

        return secret;
    }
}
