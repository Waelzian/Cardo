namespace Cardo.Shared.Abstractions;

/// <summary>
/// 网关与令牌交换使用的撤销集合。阶段 4 为数据库 + 进程内缓存的单实例实现；
/// 阶段 8 在同一接口下增加广播实现，调用方不改。
/// </summary>
public interface IRevocationSet
{
    /// <summary>会话不存在、已撤销或已过期都视为撤销。</summary>
    Task<bool> IsSessionRevokedAsync(Guid sid, CancellationToken cancellationToken);

    /// <summary>撤销后立即写正缓存，避免负缓存窗口内继续放行。</summary>
    void MarkSessionRevoked(Guid sid);

    /// <summary>内部 JWT 的 jti 是否已被显式撤销。</summary>
    Task<bool> IsTokenRevokedAsync(string jti, CancellationToken cancellationToken);

    /// <summary>撤销一个内部 JWT 的 jti，保留到其自然过期。</summary>
    Task RevokeTokenAsync(string jti, DateTimeOffset expiresAt, CancellationToken cancellationToken);
}
