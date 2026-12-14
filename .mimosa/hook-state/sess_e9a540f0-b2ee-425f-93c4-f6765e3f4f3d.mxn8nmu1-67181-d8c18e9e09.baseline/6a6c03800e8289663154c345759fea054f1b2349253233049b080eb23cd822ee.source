using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Cardo.Data;

/// <summary>仅供 dotnet ef 对身份库生成/应用迁移；运行时连接由 IdP 进程注入。</summary>
public sealed class IdpDbContextFactory : IDesignTimeDbContextFactory<IdpDbContext>
{
    // 只用于设计时构建模型；需要连接时通过 CARDO_IDP_DESIGN_TIME_CONNECTION 注入口令。
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=cardo_idp;Username=cardo";

    public IdpDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CARDO_IDP_DESIGN_TIME_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = DefaultConnection;
        }

        var options = new DbContextOptionsBuilder<IdpDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new IdpDbContext(options);
    }
}
