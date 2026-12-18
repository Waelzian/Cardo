using Cardo.Data;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>配置写与系统发布的统一事务级咨询锁顺序：Configuration → 部署锁。</summary>
internal static class GatewayLocking
{
    public static Task LockConfigurationAsync(
        CardoDbContext db,
        CancellationToken cancellationToken)
        => db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.Configuration],
            cancellationToken);

    public static Task LockDeploymentAsync(
        CardoDbContext db,
        Guid deploymentId,
        CancellationToken cancellationToken)
        => db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(deploymentId)],
            cancellationToken);

    public static async Task LockConfigurationAndDeploymentAsync(
        CardoDbContext db,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await LockConfigurationAsync(db, cancellationToken);
        await LockDeploymentAsync(db, deploymentId, cancellationToken);
    }
}
