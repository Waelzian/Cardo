using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Mc609.Management.Infrastructure;

/// <summary>数据库连通性探测。只读取版本信息，不修改任何状态。</summary>
public sealed class DatabaseProbe(NpgsqlDataSource dataSource, IConfiguration configuration)
{
    private readonly string? _connectionTarget = Sanitize(configuration.GetConnectionString("Default"));

    public string? ConnectionTarget => _connectionTarget;

    public async Task<(bool Success, string? Version, string? Error)> TestAsync(CancellationToken cancellationToken)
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
