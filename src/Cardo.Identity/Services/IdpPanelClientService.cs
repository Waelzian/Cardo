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
public sealed partial class IdpPanelClientService(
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
}
