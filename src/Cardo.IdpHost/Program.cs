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
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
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
builder.Services.Configure<DatabaseProbeOptions>(options => options.ConnectionStringName = "Idp");

builder.Services.AddMemoryCache();
builder.Services.AddIdentity();
builder.Services.AddCardoRateLimiting();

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

var idpOptions = app.Services.GetRequiredService<IOptions<IdpOptions>>().Value;
idpOptions.NormalizedIssuer();

if (string.IsNullOrWhiteSpace(idpOptions.InternalApiToken))
{
    throw new InvalidOperationException(
        "Idp:InternalApiToken 未配置；请通过环境变量 Idp__InternalApiToken 注入内部 API 服务令牌。");
}

if (string.IsNullOrWhiteSpace(idpOptions.Panel.ClientSecret))
{
    throw new InvalidOperationException(
        "Idp:Panel:ClientSecret 未配置；请与 Control Plane 使用同一值。");
}

await ApplyMigrationsAsync(app);

if (useForwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<BusinessErrorMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<ApiNoStoreMiddleware>();
app.UseMiddleware<IdpRequestGuardMiddleware>();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapIdentityEndpoints();

app.MapGet("/health", async (DatabaseProbe probe, CancellationToken cancellationToken) =>
{
    var result = await probe.TestAsync(cancellationToken);
    return result.Success
        ? Results.Ok(new { status = "healthy", service = "cardo-idp" })
        : Results.Json(
            new { status = "unhealthy", service = "cardo-idp" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.Map("/api/{**rest}", () => Results.Json(
    new { code = "not_found", message = "接口不存在。" },
    statusCode: StatusCodes.Status404NotFound));

app.Run();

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
