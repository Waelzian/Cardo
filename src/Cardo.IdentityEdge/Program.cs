using System.Net;
using Cardo.Data;
using Cardo.Identity;
using Cardo.Identity.Security;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.Shared.Abstractions;
using Cardo.IdentityEdge;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// 身份边缘是独立进程：令牌兑换读 IdP 库，路由策略读控制库，二者不跨库直读。
Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

var idpConnection = builder.Configuration.GetConnectionString("Idp");
if (string.IsNullOrWhiteSpace(idpConnection))
{
    throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Idp。");
}

var controlConnection = builder.Configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(controlConnection))
{
    throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Default（控制面库，用于路由策略）。");
}

// 未命名数据源归 IdP：Identity 的 Dapper Store 与验签密钥都读身份库。
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(idpConnection));
builder.Services.AddKeyedSingleton("control", (_, _) => NpgsqlDataSource.Create(controlConnection));

builder.Services.AddDbContext<IdpDbContext>((serviceProvider, options) =>
{
    options.UseNpgsql(serviceProvider.GetRequiredService<NpgsqlDataSource>());
    options.UseSnakeCaseNamingConvention();
});

builder.Services.AddSingleton<IClock, Cardo.Shared.Abstractions.SystemClock>();
builder.Services.AddOptions<IdpOptions>()
    .Bind(builder.Configuration.GetSection(IdpOptions.SectionName));
builder.Services.Configure<DatabaseProbeOptions>(options => options.ConnectionStringName = "Idp");

// 与 Host 共用同一密钥环（边缘要解密 OIDC 签名私钥）；证书与路径均由部署注入。
builder.Services.AddCardoDataProtection(
    builder.Configuration,
    fallbackKeysPath: null,
    requireCertificate: !builder.Environment.IsDevelopment());

var options = builder.Configuration
    .GetSection(IdentityEdgeOptions.SectionName)
    .Get<IdentityEdgeOptions>()
    ?? new IdentityEdgeOptions();

// 边缘共享密钥是唯一调用凭证：缺失时 fail-closed，不允许匿名或无密钥放行。
if (string.IsNullOrWhiteSpace(options.EdgeSharedKey))
{
    throw new InvalidOperationException(
        "IdentityEdge:EdgeSharedKey 未配置；请通过环境变量 IdentityEdge__EdgeSharedKey 注入边缘共享密钥。");
}

builder.Services.Configure<IdentityEdgeOptions>(
    builder.Configuration.GetSection(IdentityEdgeOptions.SectionName));

builder.WebHost.ConfigureKestrel(kestrel => Listen(kestrel, options.ListenAddress, options.ListenPort));

builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IdpSettingsStore>();
builder.Services.AddScoped<IdpAuditEventWriter>();
builder.Services.AddScoped<DatabaseProbe>();
builder.Services.AddSingleton<SmtpSecretProtector>();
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
