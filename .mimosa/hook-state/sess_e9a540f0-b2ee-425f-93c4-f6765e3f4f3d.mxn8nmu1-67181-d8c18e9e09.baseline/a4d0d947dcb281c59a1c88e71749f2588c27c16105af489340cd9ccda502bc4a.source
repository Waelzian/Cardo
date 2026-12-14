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
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "数据库健康检查失败。");
            return HealthCheckResult.Unhealthy("数据库不可用。");
        }
    }
}
