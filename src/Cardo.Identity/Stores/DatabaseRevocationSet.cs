using Dapper;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>
/// 单实例撤销集合：会话撤销以数据库为准并做 5 秒进程内缓存；
/// jti 撤销没有持久表，保存在进程内直到内部 JWT 自然过期。
/// 网关仍会对 opaque 令牌做实时校验，因此缓存只影响内部 JWT 的重复校验。
/// </summary>
public sealed class DatabaseRevocationSet(
    NpgsqlDataSource dataSource,
    IMemoryCache cache,
    IClock clock) : IRevocationSet
{
    private static readonly TimeSpan SessionCacheTtl = TimeSpan.FromSeconds(5);

    // 未撤销结果只缓存 1 秒，缩小撤销在多进程/多实例间的传播窗口。
    private static readonly TimeSpan ActiveSessionCacheTtl = TimeSpan.FromSeconds(1);

    public async Task<bool> IsSessionRevokedAsync(Guid sid, CancellationToken cancellationToken)
    {
        var key = SessionKey(sid);
        if (cache.TryGetValue(key, out bool cached))
        {
            return cached;
        }

        const string sql = """
            SELECT revoked_at, expires_at, absolute_expires_at
            FROM identity.sessions
            WHERE sid = @sid
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<SessionRevocationRow>(new CommandDefinition(
            sql,
            new { sid },
            cancellationToken: cancellationToken));

        // 会话不存在、已撤销、已过期都按撤销处理。
        var revoked = row is null
                      || row.RevokedAt is not null
                      || row.ExpiresAt <= clock.UtcNow
                      || row.AbsoluteExpiresAt <= clock.UtcNow;

        cache.Set(key, revoked, revoked ? SessionCacheTtl : ActiveSessionCacheTtl);
        return revoked;
    }

    public void MarkSessionRevoked(Guid sid)
        => cache.Set(SessionKey(sid), true, SessionCacheTtl);

    public Task<bool> IsTokenRevokedAsync(string jti, CancellationToken cancellationToken)
        => Task.FromResult(
            !string.IsNullOrWhiteSpace(jti)
            && cache.TryGetValue(TokenKey(jti), out _));

    public Task RevokeTokenAsync(
        string jti,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var ttl = expiresAt - clock.UtcNow;
        if (string.IsNullOrWhiteSpace(jti) || ttl <= TimeSpan.Zero)
        {
            return Task.CompletedTask;
        }

        cache.Set(TokenKey(jti), true, ttl);
        return Task.CompletedTask;
    }

    private static string SessionKey(Guid sid) => $"cardo.revoked-session:{sid:D}";

    private static string TokenKey(string jti) => $"cardo.revoked-token:{jti}";

    public sealed class SessionRevocationRow
    {
        public DateTimeOffset? RevokedAt { get; set; }

        public DateTimeOffset ExpiresAt { get; set; }

        public DateTimeOffset AbsoluteExpiresAt { get; set; }
    }
}
