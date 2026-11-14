using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Mc609.Data;

/// <summary>
/// 仅供 dotnet ef 生成迁移与更新数据库使用，运行时不走这里。
/// 连接串可用环境变量 MC609_DESIGN_TIME_CONNECTION 覆盖，便于对不同库执行迁移。
/// </summary>
public sealed class Mc609DbContextFactory : IDesignTimeDbContextFactory<Mc609DbContext>
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=mc609;Username=mc609;Password=mc609";

    public Mc609DbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("MC609_DESIGN_TIME_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = DefaultConnection;
        }

        var options = new DbContextOptionsBuilder<Mc609DbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new Mc609DbContext(options);
    }
}
