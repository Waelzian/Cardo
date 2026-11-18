using Mc609.Data;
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

builder.Services.AddManagement();
builder.Services.AddIdp();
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

// 转发头必须在任何读取 Scheme/IP 的中间件之前生效。
app.UseForwardedHeaders();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<BusinessErrorMiddleware>();
app.UseMiddleware<RequestGuardMiddleware>();

// 静态文件在鉴权前处理，避免每个资源请求都查一次会话。
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapManagement();
app.MapIdpEndpoints();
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
