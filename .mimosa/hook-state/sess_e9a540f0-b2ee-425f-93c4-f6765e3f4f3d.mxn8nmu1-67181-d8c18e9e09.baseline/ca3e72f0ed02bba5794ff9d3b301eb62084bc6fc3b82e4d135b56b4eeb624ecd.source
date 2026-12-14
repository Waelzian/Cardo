using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Cardo.Data;

/// <summary>
/// 仅供 dotnet ef 生成迁移与更新数据库使用，运行时不走这里。
/// 连接串可用环境变量 CARDO_DESIGN_TIME_CONNECTION 覆盖，便于对不同库执行迁移。
/// </summary>
public sealed class CardoDbContextFactory : IDesignTimeDbContextFactory<CardoDbContext>
{
    // 只用于设计时构建模型；需要连接时通过 CARDO_DESIGN_TIME_CONNECTION 注入口令。
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=cardo;Username=cardo";

    public CardoDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CARDO_DESIGN_TIME_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = DefaultConnection;
        }

        var options = new DbContextOptionsBuilder<CardoDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CardoDbContext(options);
    }
}
