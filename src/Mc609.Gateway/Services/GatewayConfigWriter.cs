using Mc609.Data;
using Mc609.Shared;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Gateway.Services;

/// <summary>
/// 所有网关写操作的唯一入口：事务 + advisory lock + 管理模型修改。
/// 阶段 5 起保存只写草稿（管理表），编译、快照与 pointer 切换移至发布流程。
/// </summary>
public sealed class GatewayConfigWriter(Mc609DbContext db)
{
    public async Task<T> SaveAsync<T>(
        Func<CancellationToken, Task<T>> mutate,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // 与发布/回滚串行化：保证发布事务读到一致的管理状态。
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            new object[] { Mc609AdvisoryLocks.Configuration },
            cancellationToken);

        var value = await mutate(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return value;
    }
}
