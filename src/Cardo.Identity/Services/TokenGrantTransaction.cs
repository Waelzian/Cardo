using Cardo.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>
/// 授权码兑换、refresh 轮换与设备码兑换的写入边界。
/// EF 开启事务，Dapper 存储使用同一个 NpgsqlTransaction；消费、令牌插入与族撤销
/// 要么全部提交，要么全部回滚，避免旧凭据已消费而新令牌未交付。
/// </summary>
public sealed class TokenGrantTransaction(
    CardoDbContext db,
    SigningKeyService signingKeys,
    ILogger<TokenGrantTransaction> logger) : IAsyncDisposable
{
    private IDbContextTransaction? transaction;

    public NpgsqlTransaction? Transaction { get; private set; }

    public NpgsqlTransaction ActiveTransaction
        => Transaction ?? throw new InvalidOperationException("令牌签发事务尚未开启。");

    public async Task BeginAsync(CancellationToken cancellationToken)
    {
        if (transaction is not null)
        {
            throw new InvalidOperationException("令牌签发事务已经开启。");
        }

        // 首次签发可能触发生成签名密钥。密钥必须在令牌事务之外提交，
        // 否则事务回滚后缓存中的密钥与数据库不一致，ID Token 将无法用 JWKS 验证。
        await signingKeys.GetActiveAsync(cancellationToken);

        transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        Transaction = (NpgsqlTransaction)transaction.GetDbTransaction();
    }

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        var current = transaction;
        if (current is null)
        {
            return;
        }

        await current.CommitAsync(cancellationToken);
        await ReleaseAsync();
    }

    public async Task RollbackAsync(CancellationToken cancellationToken)
    {
        var current = transaction;
        if (current is null)
        {
            return;
        }

        await current.RollbackAsync(cancellationToken);
        await ReleaseAsync();
    }

    public async ValueTask DisposeAsync()
    {
        var current = transaction;
        if (current is null)
        {
            return;
        }

        try
        {
            await current.RollbackAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "回滚令牌签发事务失败。");
        }

        await ReleaseAsync();
    }

    private async Task ReleaseAsync()
    {
        var current = transaction;
        transaction = null;
        Transaction = null;

        if (current is not null)
        {
            await current.DisposeAsync();
        }
    }
}