using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.Platform;

public sealed class DatabaseProbeOptions
{
    /// <summary>用于显示连接目标的连接串键；IdP 进程改为 Idp。</summary>
    public string ConnectionStringName { get; set; } = "Default";
}

/// <summary>数据库连通性探测。只读取版本信息，不修改任何状态。</summary>
public sealed class DatabaseProbe(
    NpgsqlDataSource dataSource,
    IConfiguration configuration,
    IOptions<DatabaseProbeOptions> options)
{
    private readonly string? _connectionTarget = Sanitize(
        configuration.GetConnectionString(options.Value.ConnectionStringName));

    public string? ConnectionTarget => _connectionTarget;

    public async Task<(bool Success, string? Version, string? Error)> TestAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand("select version()", connection);
            var version = (string?)await command.ExecuteScalarAsync(cancellationToken);
            return (true, version, null);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    private static string? Sanitize(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            return $"{builder.Host}:{builder.Port}/{builder.Database}";
        }
        catch (Exception)
        {
            return null;
        }
    }
}
