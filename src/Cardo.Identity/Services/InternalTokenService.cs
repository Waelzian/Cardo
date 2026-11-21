using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>
/// 内部 JWT 的取用入口：先查缓存，未命中回源签发。
/// 预烘焙只承担性能，回源路径始终可用。
/// </summary>
public sealed class InternalTokenService(
    InternalTokenIssuer issuer,
    IInternalTokenCache cache,
    IRevocationSet revocations,
    IClock clock,
    ILogger<InternalTokenService> logger)
{
    public async Task<CachedInternalToken?> GetOrIssueAsync(
        AccessTokenRecord accessToken,
        CancellationToken cancellationToken)
    {
        // 账户 API 等以 issuer 为受众的令牌不经过网关，不需要内部 JWT。
        if (!accessToken.ResourceIdentifier.StartsWith(CardoResourceIdentifiers.Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        // 会话已撤销或已过期时不再复用缓存，也不重新签发。
        if (accessToken.Sid is { } sid
            && await revocations.IsSessionRevokedAsync(sid, cancellationToken))
        {
            await cache.RemoveAsync(accessToken.TokenHash, cancellationToken);
            throw new InvalidOperationException("会话已撤销或已过期，不能签发内部 JWT。");
        }

        var cached = await cache.GetAsync(accessToken.TokenHash, cancellationToken);
        if (cached is not null && cached.ExpiresAt > clock.UtcNow)
        {
            return cached;
        }

        var issued = await issuer.IssueAsync(accessToken, cancellationToken);
        await cache.SetAsync(accessToken.TokenHash, issued, cancellationToken);
        return issued;
    }

    /// <summary>
    /// opaque 令牌签发后预烘焙一次。失败不阻断签发，网关仍可在未命中时回源。
    /// </summary>
    public async Task PrebakeAsync(AccessTokenRecord accessToken, CancellationToken cancellationToken)
    {
        try
        {
            await GetOrIssueAsync(accessToken, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "内部 JWT 预烘焙失败，client_id={ClientId} resource={Resource}。",
                accessToken.ClientId,
                accessToken.ResourceIdentifier);
        }
    }
}
