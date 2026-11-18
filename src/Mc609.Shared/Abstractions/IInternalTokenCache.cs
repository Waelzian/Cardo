namespace Mc609.Shared.Abstractions;

/// <summary>opaque 令牌哈希到内部 JWT 的缓存条目。撤销与资源停用时按索引失效。</summary>
public sealed record CachedInternalToken(
    string Token,
    DateTimeOffset ExpiresAt,
    Guid? UserId,
    Guid? Sid,
    string ClientId,
    string ResourceIdentifier);

/// <summary>
/// 内部 JWT 缓存。阶段 4 为单实例进程内实现；阶段 8 在同一接口下增加广播失效。
/// 缓存只承担性能，未命中必须能回源重新签发。
/// </summary>
public interface IInternalTokenCache
{
    Task<CachedInternalToken?> GetAsync(string tokenHash, CancellationToken cancellationToken);

    Task SetAsync(string tokenHash, CachedInternalToken token, CancellationToken cancellationToken);

    Task RemoveAsync(string tokenHash, CancellationToken cancellationToken);

    Task RemoveByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task RemoveBySessionAsync(Guid sid, CancellationToken cancellationToken);

    Task RemoveByClientAsync(string clientId, CancellationToken cancellationToken);

    Task RemoveByResourceAsync(string resourceIdentifier, CancellationToken cancellationToken);
}
