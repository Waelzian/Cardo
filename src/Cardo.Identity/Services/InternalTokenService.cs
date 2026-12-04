using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>内部 JWT 与映射版本；Ver 为 0 表示 Redis 写入失败，调用方仍可用 JWT 放行一次。</summary>
public sealed record MappedInternalToken(CachedInternalToken Token, int Ver);

/// <summary>
/// 内部 JWT 的取用入口：先查进程内缓存，未命中回源签发；
/// 签发结果同时写入 Redis 映射，供 cardo-auth 热路径直接读取。
/// </summary>
public sealed class InternalTokenService(
    InternalTokenIssuer issuer,
    IInternalTokenCache cache,
    ITokenMappingStore mappings,
    IRevocationSet revocations,
    IClock clock,
    ILogger<InternalTokenService> logger)
{
    public async Task<CachedInternalToken?> GetOrIssueAsync(
        AccessTokenRecord accessToken,
        CancellationToken cancellationToken)
        => (await GetOrIssueMappedAsync(accessToken, cancellationToken))?.Token;

    public async Task<MappedInternalToken?> GetOrIssueMappedAsync(
        AccessTokenRecord accessToken,
        CancellationToken cancellationToken)
    {
        // 账户 API 等以 issuer 为受众的令牌不经过网关，不需要内部 JWT。
        if (!accessToken.ResourceIdentifier.StartsWith(CardoResourceIdentifiers.Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        await EnsureSessionActiveAsync(accessToken, cancellationToken);

        var cached = await cache.GetAsync(accessToken.TokenHash, cancellationToken);
        if (cached is not null && cached.ExpiresAt > clock.UtcNow)
        {
            var cachedWrite = await mappings.WriteAsync(
                accessToken,
                cached,
                expectedVer: null,
                cancellationToken);

            if (cachedWrite.Status == TokenMappingWriteStatus.Revoked)
            {
                await cache.RemoveAsync(accessToken.TokenHash, cancellationToken);
                return null;
            }

            return new MappedInternalToken(cached, cachedWrite.Ver);
        }

        var issued = await issuer.IssueAsync(accessToken, cancellationToken);
        await cache.SetAsync(accessToken.TokenHash, issued, cancellationToken);

        var write = await mappings.WriteAsync(
            accessToken,
            issued,
            expectedVer: null,
            cancellationToken);

        if (write.Status == TokenMappingWriteStatus.Revoked)
        {
            await cache.RemoveAsync(accessToken.TokenHash, cancellationToken);
            return null;
        }

        return new MappedInternalToken(issued, write.Ver);
    }

    /// <summary>
    /// 强制续签。expectedVer 来自网关读取的映射版本；不匹配返回 null（其他实例已续签）。
    /// Redis 不可用时仍返回新 JWT，Ver=0，网关可继续放行。
    /// </summary>
    public async Task<MappedInternalToken?> RefreshAsync(
        AccessTokenRecord accessToken,
        int? expectedVer,
        CancellationToken cancellationToken)
    {
        if (!accessToken.ResourceIdentifier.StartsWith(CardoResourceIdentifiers.Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        await EnsureSessionActiveAsync(accessToken, cancellationToken);

        var issued = await issuer.IssueAsync(accessToken, cancellationToken);
        await cache.SetAsync(accessToken.TokenHash, issued, cancellationToken);

        var write = await mappings.WriteAsync(
            accessToken,
            issued,
            expectedVer,
            cancellationToken);

        if (write.Status is TokenMappingWriteStatus.Conflict or TokenMappingWriteStatus.Revoked)
        {
            await cache.RemoveAsync(accessToken.TokenHash, cancellationToken);
            return null;
        }

        return new MappedInternalToken(issued, write.Ver);
    }

    /// <summary>
    /// opaque 令牌签发后预烘焙一次。失败不阻断签发，网关仍可在未命中时回源。
    /// </summary>
    public async Task PrebakeAsync(AccessTokenRecord accessToken, CancellationToken cancellationToken)
    {
        try
        {
            await GetOrIssueMappedAsync(accessToken, cancellationToken);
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

    private async Task EnsureSessionActiveAsync(
        AccessTokenRecord accessToken,
        CancellationToken cancellationToken)
    {
        // 会话已撤销或已过期时不再复用缓存，也不重新签发。
        if (accessToken.Sid is { } sid
            && await revocations.IsSessionRevokedAsync(sid, cancellationToken))
        {
            await cache.RemoveAsync(accessToken.TokenHash, cancellationToken);
            throw new InvalidOperationException("会话已撤销或已过期，不能签发内部 JWT。");
        }
    }
}
