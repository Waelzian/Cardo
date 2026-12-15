using Cardo.Platform.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Cardo.Host.Infrastructure;

/// <summary>数据库存活检查；对外只给通用描述，异常细节只进日志。</summary>
public sealed class DatabaseHealthCheck(
    NpgsqlDataSource dataSource,
    ILogger<DatabaseHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand("select 1", connection);
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy("数据库连接正常。");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "数据库健康检查失败。");
            return HealthCheckData.Unhealthy(
                "数据库不可用。",
                "database_unavailable",
                "检查 PostgreSQL 服务及连接字符串 ConnectionStrings:Default。");
        }
    }
}
