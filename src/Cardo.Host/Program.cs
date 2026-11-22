using System.Net;
using Cardo.ControlPanel;
using Cardo.Data;
using Cardo.GatewayControl;
using Cardo.Host.Infrastructure;
using Cardo.Identity;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.AddCardoForwardedHeaders();

// 数据库统一使用 snake_case，Dapper 需要显式开启下划线列名到属性的匹配。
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

// TOTP 密钥与 OIDC 签名私钥依赖 Data Protection，密钥环必须落在持久目录。
builder.Services
    .AddDataProtection()
    .SetApplicationName("cardo")
    .PersistKeysToFileSystem(ResolveKeysDirectory(builder));

// 监听端口由 Platform 配置节显式创建；Kestrel:Endpoints 会绕过端口校验，不允许使用。
if (builder.Configuration.GetSection("Kestrel:Endpoints").Exists())
{
    throw new InvalidOperationException(
        "不支持 Kestrel:Endpoints 配置；监听端口必须通过 Platform 配置节显式创建。");
}

var listenPort = ParsePort(builder.Configuration["Platform:ListenPort"], 5080, "Platform:ListenPort");
var listenAddress = builder.Configuration["Platform:ListenAddress"] ?? "localhost";

builder.WebHost.ConfigureKestrel(options => Listen(options, listenAddress, listenPort));

builder.Services.AddPlatform();
builder.Services.AddIdentity();
builder.Services.AddControlPanel();
builder.Services.AddGatewayControl(builder.Configuration);
builder.Services.AddCardoRateLimiting();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

builder.Services
    .AddAuthentication(CardoDefaults.SessionScheme)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(
        CardoDefaults.SessionScheme,
        _ => { })
    .AddScheme<AuthenticationSchemeOptions, AccountBearerAuthenticationHandler>(
        CardoDefaults.BearerScheme,
        _ => { });

builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, AuthorizationResultHandler>();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(CardoDefaults.AccountSessionPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.SessionScheme)
        .RequireAuthenticatedUser());

    options.AddPolicy(CardoDefaults.AccountApiPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.BearerScheme)
        .RequireAuthenticatedUser());

    options.AddPolicy(CardoDefaults.SensitivePolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.SessionScheme)
        .RequireAuthenticatedUser()
        .AddRequirements(new SensitiveOperationRequirement()));

    foreach (var permission in CardoPermissions.All)
    {
        options.AddPolicy(PermissionPolicies.For(permission), policy =>
            policy.AddAuthenticationSchemes(CardoDefaults.SessionScheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim(CardoDefaults.PermissionClaim, permission)
                    || context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin)));
    }
});

var app = builder.Build();

await ApplyMigrationsAsync(app);

var webRoot = ResolveWebRoot(app);

app.UseForwardedHeaders();
app.UseMiddleware<BusinessErrorMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();

if (webRoot is not null)
{
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = webRoot });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = webRoot });
}

app.UseRouting();
app.UseMiddleware<ApiNoStoreMiddleware>();
app.UseMiddleware<RequestGuardMiddleware>();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapIdentityEndpoints();
app.MapControlPanelEndpoints();
app.MapGatewayControlEndpoints();

// 未匹配的 API 路径返回 JSON 404，避免后续前端静态文件把 /api 请求渲染成页面。
app.Map("/api/{**rest}", () => Results.Json(
    new { code = "not_found", message = "接口不存在。" },
    statusCode: StatusCodes.Status404NotFound));

// Portal routes (/login, /consent, /device, /account/*) are client-side routes.
// Missing assets still return 404 instead of an HTML shell.
if (webRoot is not null)
{
    var indexFile = webRoot.GetFileInfo("index.html");
    app.MapFallback(async context =>
    {
        var path = context.Request.Path.Value ?? string.Empty;

        if (path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase)
            || Path.HasExtension(path))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.SendFileAsync(indexFile);
    });
}

app.Run();

static PhysicalFileProvider? ResolveWebRoot(WebApplication app)
{
    var configured = app.Configuration["Web:DistPath"];
    if (!string.IsNullOrWhiteSpace(configured))
    {
        var configuredPath = Path.GetFullPath(configured);
        return Directory.Exists(configuredPath) ? new PhysicalFileProvider(configuredPath) : null;
    }

    // dotnet publish copies web/dist into wwwroot; dotnet run uses the repo build.
    var webRoot = app.Environment.WebRootPath;
    if (!string.IsNullOrWhiteSpace(webRoot) && File.Exists(Path.Combine(webRoot, "index.html")))
    {
        return new PhysicalFileProvider(webRoot);
    }

    var devPath = Path.GetFullPath(
        Path.Combine(app.Environment.ContentRootPath, "..", "..", "web", "dist"));
    return Directory.Exists(devPath) ? new PhysicalFileProvider(devPath) : null;
}

static DirectoryInfo ResolveKeysDirectory(WebApplicationBuilder builder){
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

static void Listen(KestrelServerOptions options, string address, int port)
{
    if (string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase))
    {
        options.ListenLocalhost(port);
        return;
    }

    if (address is "0.0.0.0" or "*" or "::" or "[::]")
    {
        options.ListenAnyIP(port);
        return;
    }

    if (IPAddress.TryParse(address, out var ip))
    {
        options.Listen(ip, port);
        return;
    }

    throw new InvalidOperationException($"无法解析监听地址：{address}。");
}

static async Task ApplyMigrationsAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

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
