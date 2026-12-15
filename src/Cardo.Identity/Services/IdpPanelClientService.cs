using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cardo.Identity.Services;

/// <summary>
/// 控制面板 OIDC 客户端的唯一写入点：初始化时创建，控制面启动时同步回调。
/// 客户端密钥只存哈希；面板地址由控制面提交，IdP 不再持有自己的副本。
/// </summary>
public sealed class IdpPanelClientService(
    IdpDbContext db,
    ClientAuthCache clientCache,
    IClock clock)
{
    private static readonly string[] PanelScopes =
    [
        CardoScopes.OpenId,
        CardoScopes.Profile,
        CardoScopes.Email,
        CardoScopes.OfflineAccess,
        CardoScopes.Panel,
    ];

    /// <summary>
    /// 创建或同步面板客户端。
    /// <paramref name="allowSecretUpdate"/> 为 true 时用于初始化（可重置密钥）；
    /// 为 false 时用于启动同步，密钥不匹配直接报错，避免静默改写。
    /// </summary>
    public async Task<PanelClientSyncResponse> EnsureAsync(
        PanelClientRegistration registration,
        Guid? actorId,
        bool allowSecretUpdate,
        CancellationToken cancellationToken)
    {
        var clientId = RequireClientId(registration.ClientId);
        var secret = RequireSecret(registration.ClientSecret);
        var publicBaseUrl = CardoUrl.RequireOrigin(
            registration.PublicBaseUrl,
            "PanelClientRegistration.PublicBaseUrl");
        var redirectUri = CardoUrl.Combine(publicBaseUrl, "/auth/callback");
        var postLogoutUri = CardoUrl.Combine(publicBaseUrl, "/login");
        var now = clock.UtcNow;

        IDbContextTransaction? transaction = null;

        if (db.Database.CurrentTransaction is null)
        {
            transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtext('cardo.panel.client'))",
                cancellationToken);
        }

        try
        {
            var existing = await db.OidcClients
                .Include(x => x.RedirectUris)
                .Include(x => x.Secrets)
                .Include(x => x.AllowedScopes)
                .FirstOrDefaultAsync(x => x.ClientId == clientId, cancellationToken);

            if (existing is null)
            {
                if (!allowSecretUpdate)
                {
                    throw BusinessErrorException.Conflict(
                        "panel_client_missing",
                        "面板客户端尚未注册或已被删除；请在完成初始化后于本机执行 cardo admin repair-panel-client 修复。");
                }

                var created = CreateClient(clientId, secret, redirectUri, postLogoutUri, actorId, now);
                await EnsureScopesAsync(created, cancellationToken);
                db.OidcClients.Add(created);
                await db.SaveChangesAsync(cancellationToken);

                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                    clientCache.InvalidateAll();
                }

                return new PanelClientSyncResponse(
                    clientId,
                    Created: true,
                    SecretMatched: true,
                    [redirectUri],
                    [postLogoutUri]);
            }

            var secretHash = SecureTokens.Hash(secret);
            var secretMatched = existing.Secrets.Any(x =>
                x.RevokedAt is null
                && (x.ExpiresAt is null || x.ExpiresAt > now)
                && SecureTokens.FixedTimeEquals(secretHash, x.SecretHash));

            if (!secretMatched && !allowSecretUpdate)
            {
                throw BusinessErrorException.Conflict(
                    "panel_client_secret_mismatch",
                    "控制面提交的 OIDC 客户端密钥与 IdP 中保存的哈希不一致；"
                    + "请检查 Panel:Oidc:ClientSecret 与 Idp 中的面板客户端。");
            }

            if (!secretMatched)
            {
                foreach (var secretRow in existing.Secrets.Where(x => x.RevokedAt is null))
                {
                    secretRow.RevokedAt = now;
                }

                existing.Secrets.Add(CreateSecret(secretHash, secret, actorId, now));
            }

            existing.IsSystem = true;
            existing.Enabled = true;
            existing.Type = OidcClientTypes.Web;
            existing.ConsentMode = OidcConsentModes.Preauthorized;
            existing.AllowOfflineAccess = true;
            SyncRedirectUris(existing, redirectUri, postLogoutUri, now);
            await EnsureScopesAsync(existing, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                clientCache.InvalidateAll();
            }

            return new PanelClientSyncResponse(
                clientId,
                Created: false,
                SecretMatched: secretMatched,
                [redirectUri],
                [postLogoutUri]);
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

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
