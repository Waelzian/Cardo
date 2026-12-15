using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Stores;

/// <summary>
/// opaque 令牌哈希到内部 JWT 的映射存储。IdP 是唯一写入方；
/// cardo-auth 直接读 Redis，未命中或临近过期时才调用 IdP resolve。
/// </summary>
public interface ITokenMappingStore
{
    /// <summary>未配置 Redis 时返回 false；调用方跳过映射写入，只保留 resolve 兜底。</summary>
    bool Enabled { get; }

    Task<bool> IsTombstonedAsync(string tokenHash, CancellationToken cancellationToken);

    Task<TokenMapping?> ReadAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>
    /// 写入映射并递增 ver。expectedVer 非空时使用乐观锁；不匹配返回 Conflict。
    /// Redis 不可用返回 Unavailable，不抛异常给签发路径。
    /// </summary>
    Task<TokenMappingWriteResult> WriteAsync(
        AccessTokenRecord accessToken,
        CachedInternalToken internalToken,
        int? expectedVer,
        CancellationToken cancellationToken);

    /// <summary>撤销墓碑：删除映射并写入 rev 键，TTL 锚定 opaque 到期。</summary>
    Task TombstoneAsync(
        string tokenHash,
        DateTimeOffset opaqueExpiresAt,
        CancellationToken cancellationToken);
}
