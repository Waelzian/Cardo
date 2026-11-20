using System.Net;
using Mc609.Data;
using Mc609.Gateway;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Runtime;
using Mc609.Host.Infrastructure;
using Mc609.IdP;
using Mc609.Management;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Mc609.Management.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.AddMc609ForwardedHeaders();

// 数据库统一使用 snake_case，Dapper 需要显式开启下划线列名到属性的匹配。
Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

var connectionString = builder.Configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Default。");
}

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));

builder.Services.AddDbContext<Mc609DbContext>((serviceProvider, options) =>
{
    options.UseNpgsql(serviceProvider.GetRequiredService<NpgsqlDataSource>());
    options.UseSnakeCaseNamingConvention();
});

builder.Services.AddSingleton<IClock, Mc609.Shared.Abstractions.SystemClock>();

// TOTP 密钥等需要加密的数据依赖 Data Protection，密钥环必须落在持久目录。
builder.Services
    .AddDataProtection()
    .SetApplicationName("mc609")
    .PersistKeysToFileSystem(ResolveKeysDirectory(builder));

// 平台与网关两个端点在 ConfigureKestrel 中显式创建；Urls / launchSettings 不再决定端口。
var platformPort = ParsePort(builder.Configuration["Platform:ListenPort"], 5080, "Platform:ListenPort");
var platformAddress = builder.Configuration["Platform:ListenAddress"] ?? "localhost";
var platformProtocols = ParseProtocols(
    builder.Configuration["Platform:Protocols"],
    "Platform:Protocols");

var gatewayOptions = builder.Configuration
                     .GetSection(GatewayRuntimeOptions.SectionName)
                     .Get<GatewayRuntimeOptions>()
                 ?? new GatewayRuntimeOptions();
gatewayOptions.Validate(platformPort);

// 监听端口只由 Platform / Gateway 配置显式创建；Kestrel:Endpoints 会与代码
// 中的 Listen 端点累加出第三个端口，且其上的端点不经过端口隔离守卫。
if (builder.Configuration.GetSection("Kestrel:Endpoints").Exists())
{
    throw new InvalidOperationException(
        "不支持 Kestrel:Endpoints 配置；监听端口必须通过 Platform / Gateway 配置节显式创建。");
}

builder.WebHost.ConfigureKestrel(options =>
{
    Listen(options, platformAddress, platformPort, platformProtocols);
    Listen(
        options,
        gatewayOptions.ListenAddress,
        gatewayOptions.ListenPort,
        ParseProtocols(gatewayOptions.Protocols, "Gateway:Protocols"));
});

builder.Services.AddManagement();
builder.Services.AddIdp();
builder.Services.AddGateway(builder.Configuration);
builder.Services.AddMc609RateLimiting();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

builder.Services
    .AddAuthentication(Mc609Defaults.SessionScheme)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(
        Mc609Defaults.SessionScheme,
        _ => { })
    .AddScheme<AuthenticationSchemeOptions, AccountBearerAuthenticationHandler>(
        Mc609Defaults.BearerScheme,
        _ => { });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Mc609Defaults.AccountApiPolicy, policy => policy
        .AddAuthenticationSchemes(Mc609Defaults.SessionScheme, Mc609Defaults.BearerScheme)
        .RequireAuthenticatedUser());

    options.AddPolicy(Mc609Defaults.AccountSessionPolicy, policy => policy
        .AddAuthenticationSchemes(Mc609Defaults.SessionScheme)
        .RequireAuthenticatedUser());

    // 敏感操作：具体级别由端点元数据 SensitiveOperationMetadata 决定。
    options.AddPolicy(Mc609Defaults.SensitivePolicy, policy => policy
        .AddAuthenticationSchemes(Mc609Defaults.SessionScheme)
        .RequireAuthenticatedUser()
        .AddRequirements(new SensitiveOperationRequirement()));

    foreach (var permission in Mc609Permissions.All)
    {
        options.AddPolicy(PermissionPolicies.For(permission), policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim(Mc609Defaults.PermissionClaim, permission)
                    || context.User.HasClaim(Mc609Defaults.PermissionClaim, Mc609Permissions.PlatformAdmin)));
    }
});

builder.Services.AddScoped<IAuthorizationHandler, SensitiveOperationAuthorizationHandler>();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, Mc609AuthorizationMiddlewareResultHandler>();

var app = builder.Build();

await ApplyMigrationsAsync(app);

// 1. 来源白名单必须在转发头之前，按原始 TCP 对端判定。
app.UseMiddleware<GatewaySourceGuardMiddleware>();

// 2. 转发头对两个端口都生效，沿用现有代理信任配置。
app.UseForwardedHeaders();

// 3. 全局错误转换包裹平台中间件与端点执行。
app.UseMiddleware<BusinessErrorMiddleware>();

// 4. 显式路由，守卫与端口中间件需要已选中的端点。
app.UseRouting();

// 5. 端口纵深校验。
app.UseMiddleware<GatewayPortGuardMiddleware>();

// 6. 平台端点的中间件只在平台端口执行；网关端口只跑 YARP 与令牌中间件。
app.UseWhen(
    context => context.Connection.LocalPort == platformPort,
    platform =>
    {
        platform.UseMiddleware<SecurityHeadersMiddleware>();
        platform.UseMiddleware<RequestGuardMiddleware>();
        platform.UseDefaultFiles();
        platform.UseStaticFiles();
        platform.UseCors();
        platform.UseRateLimiter();
        platform.UseAuthentication();
        platform.UseAuthorization();
    });

app.MapManagement();
app.MapIdpEndpoints();
app.MapGateway();
app.MapHealthChecks("/health");
app.MapFallbackToFile("index.html");

app.Run();

static DirectoryInfo ResolveKeysDirectory(WebApplicationBuilder builder)
{
    var configured = builder.Configuration["DataProtection:KeysPath"];
    var directory = new DirectoryInfo(
        string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(builder.Environment.ContentRootPath, "data", "keys")
            : configured);

    directory.Create();
    return directory;
}

static int ParsePort(string? value, int fallback, string key)
{
    if (string.IsNullOrWhiteSpace(value))
    {
        return fallback;
    }

    return int.TryParse(value, out var port) && port is >= 1 and <= 65535
        ? port
        : throw new InvalidOperationException($"{key} 必须在 1 到 65535 之间。");
}

static HttpProtocols ParseProtocols(string? value, string key)
{
    if (string.IsNullOrWhiteSpace(value))
    {
        return HttpProtocols.Http1;
    }

    return value.Trim().ToLowerInvariant() switch
    {
        "http1" => HttpProtocols.Http1,
        "http2" => HttpProtocols.Http2,
        _ => throw new InvalidOperationException($"{key} 只能是 Http1 或 Http2。"),
    };
}

static void Listen(
    KestrelServerOptions options,
    string address,
    int port,
    HttpProtocols protocols)
{
    void Configure(ListenOptions listen) => listen.Protocols = protocols;

    if (string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase))
    {
        options.ListenLocalhost(port, Configure);
        return;
    }

    if (address is "0.0.0.0" or "*" or "::" or "[::]")
    {
        options.ListenAnyIP(port, Configure);
        return;
    }

    if (IPAddress.TryParse(address, out var ip))
    {
        options.Listen(ip, port, Configure);
        return;
    }

    throw new InvalidOperationException($"无法解析监听地址：{address}。");
}

static async Task ApplyMigrationsAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var db = scope.ServiceProvider.GetRequiredService<Mc609DbContext>();

    try
    {
        await db.Database.MigrateAsync();
        logger.LogInformation("数据库迁移检查完成。");
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "数据库迁移失败，平台将以未初始化状态启动。");
    }
}
