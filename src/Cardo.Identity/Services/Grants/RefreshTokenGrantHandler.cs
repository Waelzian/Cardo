using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Services.Grants;

/// <summary>
/// refresh_token 轮换。消费、授权重查与令牌签发在同一事务内完成；
/// 重用检测有 10 秒宽限，避免网络重试误杀整个令牌族。
/// </summary>
public sealed class RefreshTokenGrantHandler(
    RefreshTokenStore refreshTokens,
    SessionStore sessions,
    TokenRevocationStore revocations,
    OidcGrantPolicy policy,
    TokenIssuer issuer,
    InternalTokenService internalTokens,
    TokenGrantTransaction grantTransaction,
    IdpSettingsStore settingsStore,
    UserService users,
    MfaSessionGuard mfaGuard,
    IdpAuditEventWriter audit,
    IClock clock)
{
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(10);

    public async Task<TokenResponse> HandleAsync(
        OidcClient client,
        IFormCollection form,
        CancellationToken cancellationToken)
    {
        if (!OidcClientTypes.AllowsRefreshToken(client.Type))
        {
            throw new OidcTokenException("unauthorized_client", "该客户端不能使用 refresh token。");
        }

        var plaintext = form["refresh_token"].ToString();
        if (string.IsNullOrWhiteSpace(plaintext))
        {
            throw new OidcTokenException("invalid_request", "缺少 refresh_token。");
        }

        var tokenHash = SecureTokens.Hash(plaintext);
        var existing = await refreshTokens.FindAsync(tokenHash, cancellationToken)
                       ?? throw new OidcTokenException("invalid_grant", "refresh token 无效。");

        if (!string.Equals(existing.ClientId, client.ClientId, StringComparison.Ordinal))
        {
            throw new OidcTokenException("invalid_grant", "refresh token 不属于该客户端。");
        }

        var now = clock.UtcNow;

        if (existing.UsedAt is not null)
        {
            if (now - existing.UsedAt.Value > ReuseGrace)
            {
                await revocations.RevokeByFamilyAsync(existing.FamilyId, cancellationToken);
            }

            throw new OidcTokenException("invalid_grant", "refresh token 已被使用。");
        }

        if (existing.RevokedAt is not null || existing.ExpiresAt <= now)
        {
            throw new OidcTokenException("invalid_grant", "refresh token 已失效。");
        }

        var originalScopes = TokenIssuer.SplitScopes(existing.Scope).ToHashSet(StringComparer.Ordinal);
        var requestedRaw = form["scope"].ToString();
        var requestedScopes = string.IsNullOrWhiteSpace(requestedRaw)
            ? originalScopes.ToList()
            : TokenIssuer.SplitScopes(requestedRaw)
                .Where(scope => scope != CardoScopes.OfflineAccess)
                .ToList();

        if (requestedScopes.Count == 0 || requestedScopes.Any(scope => !originalScopes.Contains(scope)))
        {
            throw new OidcTokenException("invalid_scope", "refresh 只能收窄原有 scope。");
        }

        var resource = form["resource"].ToString();
        if (!string.IsNullOrEmpty(resource)
            && !string.Equals(resource, existing.ResourceIdentifier, StringComparison.Ordinal))
        {
            throw new OidcTokenException("invalid_target", "refresh 不能改变 resource。");
        }

        var sessionSettings = (await settingsStore.GetAsync(cancellationToken)).Security.Session;

        await using var grant = grantTransaction;
        await grant.BeginAsync(cancellationToken);

        // refresh token 依赖“未显式撤销”的会话语义；锁行后注销不能与本次签发交叉。
        if (!await sessions.LockForGrantAsync(
                existing.Sid,
                requireActive: false,
                sessionSettings.AdminAbsoluteLifetime,
                CardoPermissions.PlatformAdmin,
                grant.ActiveTransaction,
                cancellationToken))
        {
            await grant.RollbackAsync(cancellationToken);
            throw new OidcTokenException("invalid_grant", "关联会话已失效。");
        }

        OidcClient currentClient;
        try
        {
            currentClient = await policy.RequireCurrentAuthorizationAsync(
                existing.ClientId,
                existing.UserId,
                existing.ResourceIdentifier,
                originalScopes,
                requireOfflineAccess: true,
                cancellationToken);
        }
        catch (OidcTokenException)
        {
            await revocations.RevokeByFamilyAsync(
                existing.FamilyId,
                cancellationToken,
                grant.ActiveTransaction);
            await grant.CommitAsync(cancellationToken);
            throw;
        }

        // 策略收紧或因子变更后，旧 refresh token 不能继续换取满足 MFA 的令牌。
        var session = await sessions.FindNotRevokedAsync(
            existing.Sid,
            grant.ActiveTransaction,
            cancellationToken);
        var user = await users.FindByIdAsync(existing.UserId, cancellationToken);

        if (session is null
            || user is null
            || user.Status != UserStatuses.Active
            || !await mfaGuard.IsSatisfiedAsync(user, session.Amr, cancellationToken))
        {
            await revocations.RevokeByFamilyAsync(
                existing.FamilyId,
                cancellationToken,
                grant.ActiveTransaction);
            await revocations.RevokeBySessionAsync(
                existing.Sid,
                cancellationToken,
                grant.ActiveTransaction);
            await grant.CommitAsync(cancellationToken);

            await audit.WriteAsync(
                "auth.mfa.token_rejected",
                existing.UserId,
                user?.UserName,
                "session",
                existing.Sid.ToString(),
                $$"""{"grant":"refresh_token","clientId":"{{existing.ClientId}}"}""",
                null,
                cancellationToken);

            throw new OidcTokenException("invalid_grant", "会话不再满足当前的多因素认证要求。");
        }

        // offline_access 允许在绝对寿命内重新激活空闲过期会话，保证新 access token
        // 能被 IdP 认证与网关解析按统一会话判定接受。
        if (session.ExpiresAt <= now)
        {
            var idleExpiresAt = now + sessionSettings.Lifetime;
            if (!await sessions.ReactivateForRefreshAsync(
                    session.Sid,
                    now,
                    idleExpiresAt,
                    grant.ActiveTransaction,
                    cancellationToken))
            {
                await grant.RollbackAsync(cancellationToken);
                throw new OidcTokenException("invalid_grant", "关联会话已失效。");
            }
        }

        var newPlaintext = OidcTokenGenerator.NewRefreshToken();
        var newRecord = new RefreshTokenRecord(
            Guid.CreateVersion7(),
            SecureTokens.Hash(newPlaintext),
            existing.FamilyId,
            existing.ClientId,
            existing.UserId,
            existing.Sid,
            existing.ResourceIdentifier,
            TokenIssuer.JoinScopes(requestedScopes),
            existing.Nonce,
            existing.AuthTime,
            existing.Amr,
            now,
            existing.ExpiresAt,
            UsedAt: null,
            RotatedTo: null,
            RevokedAt: null,
            ReuseDetectedAt: null);

        var rotation = await refreshTokens.RotateAsync(
            tokenHash,
            newRecord,
            grant.ActiveTransaction,
            cancellationToken);

        if (rotation.Record is null)
        {
            if (rotation.Replay && rotation.UsedAt is { } usedAt)
            {
                if (now - usedAt <= ReuseGrace)
                {
                    // 并发刷新的失败方：宽限内只拒绝，不撤族。
                    await grant.RollbackAsync(cancellationToken);
                }
                else
                {
                    await revocations.RevokeByFamilyAsync(
                        existing.FamilyId,
                        cancellationToken,
                        grant.ActiveTransaction);
                    await grant.CommitAsync(cancellationToken);
                }
            }
            else
            {
                await grant.RollbackAsync(cancellationToken);
            }

            throw new OidcTokenException("invalid_grant", "refresh token 已被使用。");
        }

        var issued = await issuer.IssueForRefreshAsync(
            existing,
            currentClient,
            requestedScopes,
            newPlaintext,
            grant.ActiveTransaction,
            cancellationToken);

        await grant.CommitAsync(cancellationToken);

        // 预烘焙在提交后执行：回滚不会留下孤儿缓存，读取的也是已提交状态。
        await internalTokens.PrebakeAsync(issued.AccessRecord, cancellationToken);
        return issued.Response;
    }
}