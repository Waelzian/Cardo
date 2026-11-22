using System.Net;
using Cardo.Data;
using Cardo.Identity.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Cardo.IdentityEdge;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// 身份边缘是独立进程：只装配令牌兑换链路，不挂控制面板，也不运行 OIDC 清理任务。
Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

var connectionString = builder.Configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Default。");
}

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));

builder.Services.AddDbContext<CardoDbContext>((serviceProvider, options) =>
{
    options.UseNpgsql(serviceProvider.GetRequiredService<NpgsqlDataSource>());
    options.UseSnakeCaseNamingConvention();
});

builder.Services.AddSingleton<IClock, Cardo.Shared.Abstractions.SystemClock>();

builder.Services
    .AddDataProtection()
    .SetApplicationName("cardo")
    .PersistKeysToFileSystem(ResolveKeysDirectory(builder));

var options = builder.Configuration
    .GetSection(IdentityEdgeOptions.SectionName)
    .Get<IdentityEdgeOptions>()
    ?? new IdentityEdgeOptions();

builder.Services.Configure<IdentityEdgeOptions>(
    builder.Configuration.GetSection(IdentityEdgeOptions.SectionName));

builder.WebHost.ConfigureKestrel(kestrel => Listen(kestrel, options.ListenAddress, options.ListenPort));

builder.Services.AddPlatform();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<SigningKeyProtector>();
builder.Services.AddIdentityEdgeCore();
builder.Services.AddRoutePolicyReader();
builder.Services.AddSingleton<EdgeMetrics>();

var app = builder.Build();

app.MapInternalAuthorizeEndpoint();
app.MapInternalMetricsEndpoint();

app.MapGet("/health", async (DatabaseProbe probe, CancellationToken cancellationToken) =>
{
    var result = await probe.TestAsync(cancellationToken);
    return result.Success
        ? Results.Ok(new { status = "healthy" })
        : Results.Json(new { status = "unhealthy" }, statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.Run();

static DirectoryInfo ResolveKeysDirectory(WebApplicationBuilder builder)
{
    var configured = builder.Configuration["DataProtection:KeysPath"];
    var path = string.IsNullOrWhiteSpace(configured)
        ? Path.Combine(builder.Environment.ContentRootPath, "data", "keys")
        : Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(builder.Environment.ContentRootPath, configured);

    var directory = new DirectoryInfo(path);
    directory.Create();
    return directory;
}

static void Listen(KestrelServerOptions kestrel, string address, int port)
{
    if (port is < 1 or > 65535)
    {
        throw new InvalidOperationException("IdentityEdge:ListenPort 必须在 1 到 65535 之间。");
    }

    if (string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase))
    {
        kestrel.ListenLocalhost(port);
        return;
    }

    if (address is "0.0.0.0" or "*" or "::" or "[::]")
    {
        kestrel.ListenAnyIP(port);
        return;
    }

    if (IPAddress.TryParse(address, out var ip))
    {
        kestrel.Listen(ip, port);
        return;
    }

    throw new InvalidOperationException($"无法解析 IdentityEdge 监听地址：{address}。");
}
