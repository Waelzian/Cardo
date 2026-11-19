using Mc609.Data;
using Mc609.Gateway.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Mc609.Gateway.Services;

public sealed record GatewaySaveResult<T>(T Value, GatewayApplyOutcome Apply);

/// <summary>
/// 所有网关写操作的唯一入口：事务 + advisory lock + 管理模型修改 + 编译 + 快照
/// + 切换 pointer + 提交 + 等待 YARP 确认。编译或校验失败整体回滚。
/// </summary>
public sealed class GatewayConfigWriter(
    Mc609DbContext db,
    GatewayConfigCompiler compiler,
    GatewayConfigPublisher publisher,
    GatewayRuntimeReloader reloader,
    ILogger<GatewayConfigWriter> logger)
{
    // “MC609GTW” 的 ASCII 十六进制，与其他配置写共享同一事务级锁。
    private const long ConfigurationLockKey = 0x4D43363039475457;

    public async Task<GatewaySaveResult<T>> SaveAsync<T>(
        Func<CancellationToken, Task<T>> mutate,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        GatewayPublishResult published;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0})",
                new object[] { ConfigurationLockKey },
                cancellationToken);

            var value = await mutate(cancellationToken);

            var input = await LoadCompileInputAsync(cancellationToken);
            var compiled = await compiler.CompileAsync(input, cancellationToken);
            published = await publisher.PublishAsync(compiled, actorId, cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            var apply = await reloader.ApplyAndWaitAsync(published.Version, cancellationToken);
            logger.LogInformation(
                "网关配置保存完成：快照版本 {Version}，应用状态 {Status}。",
                published.Version,
                apply.Status);

            return new GatewaySaveResult<T>(value, apply);
        }
    }

    private async Task<GatewayCompileInput> LoadCompileInputAsync(CancellationToken cancellationToken)
        => new(
            await db.GatewayApplications.AsNoTracking().ToListAsync(cancellationToken),
            await db.GatewayRoutes.AsNoTracking().ToListAsync(cancellationToken),
            await db.GatewayClusters.AsNoTracking().ToListAsync(cancellationToken),
            await db.GatewayDestinations.AsNoTracking().ToListAsync(cancellationToken));
}
