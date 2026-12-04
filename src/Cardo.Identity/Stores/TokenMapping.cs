namespace Cardo.Identity.Stores;

/// <summary>Redis 中的一条 opaque → 内部 JWT 映射。</summary>
public sealed record TokenMapping(
    string Jwt,
    long JwtExp,
    long OpaqueExp,
    string? Sub,
    string ClientId,
    string Resource,
    string Scope,
    string? Sid,
    int Ver,
    long UpdatedAt);

public enum TokenMappingWriteStatus
{
    /// <summary>已写入并递增版本号。</summary>
    Written,

    /// <summary>期望版本不匹配；其他实例已完成续签。</summary>
    Conflict,

    /// <summary>撤销墓碑已存在；禁止写入，避免撤销令牌复活。</summary>
    Revoked,

    /// <summary>Redis 不可用或写入超时；调用方继续使用刚签发的 JWT。</summary>
    Unavailable,
}

/// <summary>映射写入结果；Ver 为写入后的版本，Unavailable 时为 0。</summary>
public sealed record TokenMappingWriteResult(TokenMappingWriteStatus Status, int Ver)
{
    public bool Written => Status == TokenMappingWriteStatus.Written;
}
