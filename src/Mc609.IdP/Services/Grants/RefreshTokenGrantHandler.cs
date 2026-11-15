using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Security;
using Mc609.IdP.Stores;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Mc609.IdP.Services.Grants;

/// <summary>refresh_token 轮换。重用检测有 10 秒宽限，避免网络重试误杀整个令牌族。</summary>
public sealed class RefreshTokenGrantHandler(
    RefreshTokenStore refreshTokens,
    SessionStore sessions,
    ConsentService consents,
    TokenRevocationStore revocations,
    TokenIssuer issuer,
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

        if (await sessions.FindNotRevokedAsync(existing.Sid, cancellationToken) is null)
        {
            throw new OidcTokenException("invalid_grant", "关联会话已失效。");
        }

        var granted = await consents.GetGrantedScopesAsync(existing.UserId, client.Id, cancellationToken);
        if (!granted.Contains(Mc609Scopes.OfflineAccess))
        {
            await revocations.RevokeByFamilyAsync(existing.FamilyId, cancellationToken);
            throw new OidcTokenException("invalid_grant", "离线访问授权已被撤销。");
        }

        var originalScopes = TokenIssuer.SplitScopes(existing.Scope).ToHashSet(StringComparer.Ordinal);
        var requestedRaw = form["scope"].ToString();
        var requestedScopes = string.IsNullOrWhiteSpace(requestedRaw)
            ? originalScopes.ToList()
            : TokenIssuer.SplitScopes(requestedRaw)
                .Where(scope => scope != Mc609Scopes.OfflineAccess)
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

        var rotation = await refreshTokens.RotateAsync(tokenHash, newRecord, cancellationToken);
        if (rotation.Record is null)
        {
            if (rotation.Replay)
            {
                await revocations.RevokeByFamilyAsync(existing.FamilyId, cancellationToken);
            }

            throw new OidcTokenException("invalid_grant", "refresh token 已被使用。");
        }

        return await issuer.IssueForRefreshAsync(
            existing,
            client,
            requestedScopes,
            newPlaintext,
            cancellationToken);
    }
}
