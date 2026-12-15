using Cardo.IdpHost.Infrastructure;
using System.Net;
using System.Text.Json;
using Cardo.Data;
using Cardo.Identity;
using Cardo.Identity.Security;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

var useForwardedHeaders = builder.AddCardoForwardedHeaders();

var connectionString = builder.Configuration.GetConnectionString("Idp");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Idp。");
}

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));

builder.Services.AddDbContext<IdpDbContext>((serviceProvider, options) =>
{
    options.UseNpgsql(serviceProvider.GetRequiredService<NpgsqlDataSource>());
    options.UseSnakeCaseNamingConvention();
});

builder.Services.AddSingleton<IClock, Cardo.Shared.Abstractions.SystemClock>();
builder.Services.AddHttpContextAccessor();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new UtcDateTimeOffsetConverter()));

builder.Services.AddCardoDataProtection(
    builder.Configuration,
    Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Cardo",
        "keys"),
    requireCertificate: !builder.Environment.IsDevelopment());

builder.Services.AddOptions<IdpOptions>()
    .Bind(builder.Configuration.GetSection(IdpOptions.SectionName));
builder.Services.Configure<TokenMappingOptions>(
    builder.Configuration.GetSection(TokenMappingOptions.SectionName));
builder.Services.Configure<DatabaseProbeOptions>(options => options.ConnectionStringName = "Idp");

builder.Services.AddMemoryCache();
builder.Services.AddIdentity();
builder.Services.AddCardoRateLimiting();
builder.Services.AddCardoApiErrors(builder.Configuration);
builder.Services.AddSingleton<Cardo.Platform.Health.BackgroundServiceHealthRegistry>();
builder.Services.AddHealthChecks()
    .AddCheck<Cardo.IdpHost.Infrastructure.IdpDatabaseHealthCheck>("database", tags: ["ready"])
    .AddCheck<Cardo.IdpHost.Infrastructure.IdpConfigurationHealthCheck>("configuration", tags: ["ready"])
    .AddCheck<Cardo.IdpHost.Infrastructure.IdpRedisTokenMappingHealthCheck>("redis", tags: ["ready"])
    .AddCheck<Cardo.Platform.Health.BackgroundServiceHealthCheck>("background-services", tags: ["ready"]);

var listenPort = ParsePort(builder.Configuration["Idp:ListenPort"], 5081, "Idp:ListenPort");
var listenAddress = builder.Configuration["Idp:ListenAddress"] ?? "127.0.0.1";

builder.WebHost.ConfigureKestrel(options =>
{
    Listen(options, listenAddress, listenPort);
});

builder.Services
    .AddAuthentication(CardoDefaults.SessionScheme)
    .AddScheme<AuthenticationSchemeOptions, IdpSessionAuthenticationHandler>(
        CardoDefaults.SessionScheme,
        _ => { })
    .AddScheme<AuthenticationSchemeOptions, IdpAccessTokenAuthenticationHandler>(
        CardoDefaults.IdpAccessTokenScheme,
        _ => { });

builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuthorizationResultHandler>();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(CardoDefaults.AccountSessionPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.SessionScheme)
        .RequireAuthenticatedUser());

    options.AddPolicy(CardoDefaults.AccountApiPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.IdpAccessTokenScheme)
        .RequireAuthenticatedUser());

    // 账户凭据（Step-up、TOTP 绑定）接受浏览器会话，或 BFF 转发的首方面板令牌。
    // 普通业务 access token 没有面板标记，不能借此改动用户凭据。
    options.AddPolicy(CardoDefaults.AccountPanelPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.IdpAccessTokenScheme)
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            context.User.HasClaim(CardoDefaults.PanelTokenClaim, "true")
            || !context.User.HasClaim(claim => claim.Type == CardoDefaults.ClientIdClaim)));

    options.AddPolicy(CardoDefaults.SensitivePolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.IdpAccessTokenScheme)
        .RequireAuthenticatedUser()
        .AddRequirements(new SensitiveOperationRequirement()));

    foreach (var permission in CardoPermissions.All)
    {
        options.AddPolicy(PermissionPolicies.For(permission), policy =>
            policy.AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.IdpAccessTokenScheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim(CardoDefaults.PermissionClaim, permission)
                    || context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin)));
    }
});

var app = builder.Build();
var portalRoot = ResolvePortalRoot(app);

var idpOptions = app.Services.GetRequiredService<IOptions<IdpOptions>>().Value;
idpOptions.NormalizedIssuer(requireHttps: !app.Environment.IsDevelopment());

if (string.IsNullOrWhiteSpace(idpOptions.InternalApiToken))
{
    throw new InvalidOperationException(
        "Idp:InternalApiToken 未配置；请通过环境变量 Idp__InternalApiToken 注入内部 API 服务令牌。");
}

await ApplyMigrationsAsync(app);

if (useForwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<RequestTraceMiddleware>();
app.UseMiddleware<BusinessErrorMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();

if (portalRoot is not null)
{
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = portalRoot });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = portalRoot });
}

app.UseMiddleware<ApiNoStoreMiddleware>();
app.UseMiddleware<IdpRequestGuardMiddleware>();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapIdentityEndpoints();
app.MapIdpHealth();

app.Map("/api/{**rest}", (HttpContext context) => Results.Json(
    new ApiErrorResponse(
        "not_found",
        "接口不存在。",
        null,
        null,
        RequestTrace.GetOrCreate(context)),
    statusCode: StatusCodes.Status404NotFound));

// 门户只在 IdP origin 提供；未知路径不返回 SPA 外壳，避免掩盖错误的 OIDC 地址。
if (portalRoot is not null)
{
    var indexFile = portalRoot.GetFileInfo("index.html");
    app.MapFallback(async context =>
    {
        var path = context.Request.Path.Value ?? string.Empty;

        if (!IsPortalPath(path)
            || path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase)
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

static PhysicalFileProvider? ResolvePortalRoot(WebApplication app)
{
    var configured = app.Configuration["Web:PortalDistPath"];
    if (!string.IsNullOrWhiteSpace(configured))
    {
        var configuredPath = Path.GetFullPath(configured);
        return Directory.Exists(configuredPath) ? new PhysicalFileProvider(configuredPath) : null;
    }

    // dotnet publish 把门户构建复制到 wwwroot；dotnet run 读取仓库构建产物。
    var webRoot = app.Environment.WebRootPath;
    if (!string.IsNullOrWhiteSpace(webRoot) && File.Exists(Path.Combine(webRoot, "index.html")))
    {
        return new PhysicalFileProvider(webRoot);
    }

    var devPath = Path.GetFullPath(
        Path.Combine(app.Environment.ContentRootPath, "..", "..", "web", "dist", "portal"));
    return Directory.Exists(devPath) ? new PhysicalFileProvider(devPath) : null;
}

static bool IsPortalPath(string path)
{
    if (path is "" or "/")
    {
        return true;
    }

    string[] prefixes =
    [
        "/login",
        "/select-account",
        "/consent",
        "/device",
        "/register",
        "/verify-email",
        "/invite",
        "/account",
    ];

    return prefixes.Any(prefix =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));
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

    throw new InvalidOperationException($"无法解析 IdP 监听地址：{address}。");
}

static async Task ApplyMigrationsAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var db = scope.ServiceProvider.GetRequiredService<IdpDbContext>();

    try
    {
        await db.Database.OpenConnectionAsync();

        try
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_lock(hashtext('cardo.idp.schema.migrations'))");

            try
            {
                await db.Database.MigrateAsync();
                logger.LogInformation("IdP 数据库迁移检查完成。");
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync(
                    "SELECT pg_advisory_unlock(hashtext('cardo.idp.schema.migrations'))");
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
    catch (Exception ex)
    {
        logger.LogCritical(ex, "IdP 数据库迁移失败。");
        throw;
    }
}
