using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Mc609.Data;

/// <summary>仅供 dotnet ef 生成迁移使用，运行时不走这里。</summary>
public sealed class Mc609DbContextFactory : IDesignTimeDbContextFactory<Mc609DbContext>
{
    private const string DesignTimeConnection =
        "Host=localhost;Port=5432;Database=mc609;Username=mc609;Password=mc609";

    public Mc609DbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<Mc609DbContext>()
            .UseNpgsql(DesignTimeConnection)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new Mc609DbContext(options);
    }
}
