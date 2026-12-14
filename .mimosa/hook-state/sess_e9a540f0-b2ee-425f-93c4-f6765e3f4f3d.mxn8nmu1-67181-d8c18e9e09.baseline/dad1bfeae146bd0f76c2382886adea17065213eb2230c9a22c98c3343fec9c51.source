using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>
/// SPA 客户端的 CORS origin 白名单。来源是已启用 SPA 客户端的 redirect_uri origin。
/// 阶段 2 单实例，使用进程内集合；管理员改动客户端后主动刷新。
/// </summary>
public static class OidcCorsOrigins
{
    private static volatile HashSet<string> _origins = new(StringComparer.Ordinal);

    public static bool IsAllowed(string origin) => _origins.Contains(origin.TrimEnd('/'));

    public static async Task RefreshAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT DISTINCT r.uri
            FROM oidc.client_redirect_uris r
            JOIN oidc.clients c ON c.id = r.client_id
            WHERE c.enabled = true AND c.type = 'spa' AND r.kind = 'redirect'
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var uris = await connection.QueryAsync<string>(new CommandDefinition(
            sql,
            cancellationToken: cancellationToken));

        var origins = new HashSet<string>(StringComparer.Ordinal);
        foreach (var uri in uris)
        {
            if (Uri.TryCreate(uri, UriKind.Absolute, out var parsed)
                && parsed.Scheme is "http" or "https")
            {
                origins.Add(parsed.GetLeftPart(UriPartial.Authority));
            }
        }

        _origins = origins;
    }
}

/// <summary>启动时加载一次，之后每分钟刷新，避免跨实例时长期不一致。</summary>
public sealed class OidcCorsRefresher(
    NpgsqlDataSource dataSource,
    ILogger<OidcCorsRefresher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await OidcCorsOrigins.RefreshAsync(dataSource, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "刷新 OIDC CORS origin 白名单失败。");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
