using Cardo.Data;
using Cardo.Identity;
using Cardo.Identity.Settings;
using Cardo.Platform.Health;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.IdpHost.Infrastructure;

public sealed class IdpDatabaseHealthCheck(
    NpgsqlDataSource dataSource,
    ILogger<IdpDatabaseHealthCheck> logger) : IHealthCheck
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
            return HealthCheckResult.Healthy("身份数据库连接正常。");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "身份数据库健康检查失败。");
            return HealthCheckData.Unhealthy(
                "身份数据库不可用。",
                "database_unavailable",
                "检查 PostgreSQL 服务及连接字符串 ConnectionStrings:Idp。");
        }
    }
}

public sealed class IdpConfigurationHealthCheck(
    IOptions<IdpOptions> idpOptions,
    IOptions<TokenMappingOptions> tokenMapping) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var options = idpOptions.Value;

        if (string.IsNullOrWhiteSpace(options.InternalApiToken))
        {
            return Task.FromResult(HealthCheckData.Unhealthy(
                "缺少配置 Idp:InternalApiToken。",
                "config_missing",
                "通过环境变量 Idp__InternalApiToken 注入内部 API 令牌，并与控制面 Gateway:CardoAuth:ServiceToken 保持一致。"));
        }

        try
        {
            options.NormalizedIssuer();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Task.FromResult(HealthCheckData.Unhealthy(
                $"配置 Idp:Issuer 不合法：{ex.Message}",
                "config_invalid",
                "Idp:Issuer 必须是纯 http/https origin，不能包含路径、查询或片段。"));
        }

        if (tokenMapping.Value.Enabled)
        {
            return Task.FromResult(HealthCheckResult.Healthy("身份服务关键配置自检通过（已启用 Redis 令牌映射）。"));
        }

        return Task.FromResult(HealthCheckResult.Healthy("身份服务关键配置自检通过（未启用 Redis 令牌映射）。"));
    }
}

/// <summary>TokenMapping Redis 连通性；未配置为跳过，已配置不可达为降级。</summary>
public sealed class IdpRedisTokenMappingHealthCheck(
    IOptions<TokenMappingOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString = options.Value.ConnectionString;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return HealthCheckResult.Healthy("未配置 Redis 令牌映射。");
        }

        if (!TryParseEndpoint(connectionString, out var host, out var port, out var password))
        {
            return HealthCheckData.Degraded(
                "TokenMapping:ConnectionString 无法解析出 Redis 地址。",
                "redis_invalid_config",
                "检查 TokenMapping:ConnectionString 格式，例如 redis:6379,password=***,abortConnect=false。");
        }

        var result = await RedisHealthProbe.ProbeAsync(
            host,
            port,
            password,
            TimeSpan.FromSeconds(1),
            cancellationToken);

        if (result == RedisProbeResult.Ok)
        {
            return HealthCheckResult.Healthy("Redis 令牌映射连接正常。");
        }

        if (result == RedisProbeResult.AuthFailed)
        {
            return HealthCheckData.Degraded(
                "Redis 令牌映射认证失败。",
                "redis_auth_failed",
                "检查 TokenMapping:ConnectionString 中的 password 与 Redis requirepass 是否一致。");
        }

        return HealthCheckData.Degraded(
            "Redis 令牌映射不可达。",
            "redis_unavailable",
            "确认 Redis 服务运行，或清空 TokenMapping:ConnectionString 仅使用 resolve 兜底。");
    }

    private static bool TryParseEndpoint(
        string connectionString,
        out string host,
        out int port,
        out string? password)
    {
        host = string.Empty;
        port = 6379;
        password = null;

        foreach (var part in connectionString.Split(',', ';', StringSplitOptions.RemoveEmptyEntries))
        {
            var token = part.Trim();
            if (token.Length == 0)
            {
                continue;
            }

            if (token.Contains('=', StringComparison.Ordinal))
            {
                var eq = token.IndexOf('=');
                var key = token[..eq].Trim();
                var value = token[(eq + 1)..].Trim();
                if ((key.Equals("password", StringComparison.OrdinalIgnoreCase)
                     || key.Equals("pwd", StringComparison.OrdinalIgnoreCase))
                    && value.Length > 0)
                {
                    password = value;
                }

                continue;
            }

            if (token.StartsWith("redis://", StringComparison.OrdinalIgnoreCase))
            {
                token = token["redis://".Length..];
            }

            var separator = token.LastIndexOf(':');
            if (separator > 0 && separator < token.Length - 1
                && int.TryParse(token[(separator + 1)..], out var parsedPort))
            {
                host = token[..separator];
                port = parsedPort;
                if (host.Length == 0 || port is <= 0 or > 65535)
                {
                    return false;
                }

                continue;
            }

            host = token;
        }

        return host.Length > 0 && port is > 0 and <= 65535;
    }
}

/// <summary>IdP 未初始化（数据被清空或尚未完成向导）时 /health/ready 必须报告异常。</summary>
public sealed class IdpInitializedHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IdpDbContext>();

            // 直接查库，避免设置快照短缓存掩盖“身份库被清空”的情况。
            var initialized = await db.IdpSettings
                                  .AsNoTracking()
                                  .AnyAsync(x => x.Key == IdpSettingKeys.InitializedAt, cancellationToken)
                              || await db.Users.AsNoTracking().AnyAsync(cancellationToken);

            if (initialized)
            {
                return HealthCheckResult.Healthy("身份服务已完成初始化。");
            }

            return HealthCheckData.Unhealthy(
                "身份服务尚未初始化。",
                "idp_not_initialized",
                "完成初始化向导；若身份库被清空，请按 README 恢复或重新初始化。");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckData.Unhealthy(
                "身份服务初始化状态检查失败。",
                "idp_initialization_check_failed",
                "检查身份数据库连接与迁移是否完成。");
        }
    }
}
