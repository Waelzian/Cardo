using Mc609.Data;
using Mc609.Host.Infrastructure;
using Mc609.Management;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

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

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddManagement();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

builder.Services
    .AddAuthentication(Mc609Defaults.CookieScheme)
    .AddCookie(Mc609Defaults.CookieScheme, options =>
    {
        options.Cookie.Name = Mc609Defaults.CookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };

        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Mc609Defaults.PlatformAdminPolicy, policy =>
        policy.RequireAuthenticatedUser()
            .RequireClaim(Mc609Defaults.PlatformAdminClaim, "true"));
});

var app = builder.Build();

await ApplyMigrationsAsync(app);

app.UseMiddleware<RequestGuardMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapManagement();
app.MapHealthChecks("/health");
app.MapFallbackToFile("index.html");

app.Run();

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
