using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Apps;
using Cardo.Certificates;
using Cardo.ControlPanel;
using Cardo.Data;
using Cardo.GatewayControl;
using Cardo.Host.Infrastructure;
using Cardo.Host.PanelAuth;
using Cardo.Observability;
using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Platform.Security;
using Cardo.ServerControl;
using Cardo.ServerControl.Grpc;
using Cardo.ServerControl.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Cardo.GatewayControl.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

var useForwardedHeaders = builder.AddCardoForwardedHeaders();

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

// 审计需要 request id 与 User-Agent；请求 ID 由 BusinessErrorMiddleware 写入 Items。
builder.Services.AddHttpContextAccessor();

// 统一 UTC RFC3339 毫秒（Z）输出，避免 DateTimeOffset 序列化成 +00:00。
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new UtcDateTimeOffsetConverter()));

// TOTP 密钥与 OIDC 签名私钥依赖 Data Protection；密钥环移出源码树，非 Development 必须证书保护。
builder.Services.AddCardoDataProtection(
    builder.Configuration,
    Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Cardo",
        "keys"),
    requireCertificate: !builder.Environment.IsDevelopment());

// 监听端口由 Platform 配置节显式创建；Kestrel:Endpoints 会绕过端口校验，不允许使用。
if (builder.Configuration.GetSection("Kestrel:Endpoints").Exists())
{
    throw new InvalidOperationException(
        "不支持 Kestrel:Endpoints 配置；监听端口必须通过 Platform 配置节显式创建。");
}

var listenPort = ParsePort(builder.Configuration["Platform:ListenPort"], 5080, "Platform:ListenPort");
var listenAddress = builder.Configuration["Platform:ListenAddress"] ?? "localhost";
var agentPort = ParsePort(builder.Configuration["Platform:AgentListenPort"], 5443, "Platform:AgentListenPort");
var agentAddress = builder.Configuration["Platform:AgentListenAddress"] ?? "127.0.0.1";
var agentCertificate = LoadAgentCertificate(builder.Configuration, builder.Environment);
builder.Services.AddSingleton(new AgentEndpointCertificate(agentCertificate));

builder.WebHost.ConfigureKestrel(options =>
{
    HostLimits.Apply(options, builder.Configuration);
    Listen(options, listenAddress, listenPort);
    ListenHttps(options, agentAddress, agentPort, agentCertificate);
});

builder.Services.AddPlatform();
builder.Services.AddPanelAuth(builder.Configuration);
builder.Services.AddControlPanel();
builder.Services.AddCertificates();
builder.Services.AddGatewayControl(builder.Configuration);
builder.Services.AddServerControl(builder.Configuration);
builder.Services.AddApps(builder.Configuration);
builder.Services.AddObservability(builder.Configuration);

builder.Services.AddCors();
builder.Services.AddCardoApiErrors(builder.Configuration);

// Agent 发行包最大 200MB：multipart 默认 128MB 上限会在 128–200MB 区间直接失败。
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 220L * 1024 * 1024;
});

builder.Services.AddGrpc();
builder.Services.AddScoped<Cardo.Host.AgentProtocol.AgentControlGrpcRouter>();
builder.Services.AddCardoRateLimiting();
builder.Services.AddSingleton<Cardo.Platform.Health.BackgroundServiceHealthRegistry>();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"])
    .AddCheck<PanelClientRegistrationHealthCheck>("panel-client", tags: ["ready"])
    .AddCheck<Cardo.Host.Infrastructure.HealthChecks.ConfigurationHealthCheck>("configuration", tags: ["ready"])
    .AddCheck<Cardo.Host.Infrastructure.HealthChecks.IdpReadinessHealthCheck>("idp", tags: ["ready"])
    .AddCheck<Cardo.Host.Infrastructure.HealthChecks.ClickHouseReadinessHealthCheck>("clickhouse", tags: ["ready"])
    .AddCheck<Cardo.Host.Infrastructure.HealthChecks.RedisReadinessHealthCheck>("redis", tags: ["ready"])
    .AddCheck<Cardo.Platform.Health.BackgroundServiceHealthCheck>("background-services", tags: ["ready"]);

builder.Services
    .AddAuthentication(CardoDefaults.PanelSessionScheme)
    .AddScheme<AuthenticationSchemeOptions, PanelAuthenticationHandler>(
        CardoDefaults.PanelSessionScheme,
        _ => { })
    .AddScheme<AuthenticationSchemeOptions, PanelBearerAuthenticationHandler>(
        CardoDefaults.BearerScheme,
        _ => { })
    .AddScheme<AuthenticationSchemeOptions, AgentCertificateAuthenticationHandler>(
        CardoDefaults.AgentScheme,
        _ => { })
    .AddScheme<AuthenticationSchemeOptions, ServerAgentAuthenticationHandler>(
        CardoDefaults.ServerAgentScheme,
        _ => { });

builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, AuthorizationResultHandler>();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(CardoDefaults.AccountSessionPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme)
        .RequireAuthenticatedUser());

    options.AddPolicy(CardoDefaults.AccountApiPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme, CardoDefaults.BearerScheme)
        .RequireAuthenticatedUser());

    options.AddPolicy(CardoDefaults.SensitivePolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme, CardoDefaults.BearerScheme)
        .RequireAuthenticatedUser()
        .AddRequirements(new SensitiveOperationRequirement()));

    options.AddPolicy(CardoDefaults.AgentPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.AgentScheme)
        .RequireAuthenticatedUser());

    options.AddPolicy(CardoDefaults.ServerAgentPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.ServerAgentScheme)
        .RequireAuthenticatedUser());

    options.AddPolicy(CardoDefaults.ControlAgentPolicy, policy => policy
        .AddAuthenticationSchemes(CardoDefaults.AgentScheme, CardoDefaults.ServerAgentScheme)
        .RequireAuthenticatedUser());

    foreach (var permission in CardoPermissions.All)
    {
        options.AddPolicy(PermissionPolicies.For(permission), policy =>
            policy.AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme, CardoDefaults.BearerScheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim(CardoDefaults.PermissionClaim, permission)
                    || context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin)));
    }
});

var app = builder.Build();

var panelOptions = app.Services.GetRequiredService<IOptions<PanelOptions>>().Value;
var requireHttps = !app.Environment.IsDevelopment();
panelOptions.NormalizedPublicBaseUrl(requireHttps);
var idpOptions = app.Services.GetRequiredService<IOptions<IdpConnectionOptions>>().Value;
idpOptions.NormalizedIssuer(requireHttps);
idpOptions.NormalizedInternalUrl();

if (string.IsNullOrWhiteSpace(panelOptions.Oidc.ClientId))
{
    throw new InvalidOperationException("Panel:Oidc:ClientId 未配置；面板拒绝启动。");
}

if (string.IsNullOrWhiteSpace(panelOptions.Oidc.ClientSecret)
    || panelOptions.Oidc.ClientSecret.Length < 16)
{
    throw new InvalidOperationException(
        "Panel:Oidc:ClientSecret 未配置或少于 16 个字符；请与控制面 OIDC 客户端使用同一值。");
}

await ApplyMigrationsAsync(app);

using (var consistencyScope = app.Services.CreateScope())
{
    var platformSettings = consistencyScope.ServiceProvider.GetRequiredService<PlatformSettingsStore>();
    var snapshot = await platformSettings.GetAsync(CancellationToken.None);

    if (!string.IsNullOrWhiteSpace(snapshot.PublicBaseUrl)
        && !string.Equals(
            snapshot.PublicBaseUrl.TrimEnd('/'),
            panelOptions.NormalizedPublicBaseUrl(),
            StringComparison.OrdinalIgnoreCase))
    {
        app.Logger.LogWarning(
            "PlatformSettings.PublicBaseUrl={Stored} 与 Panel:PublicBaseUrl={Configured} 不一致；"
            + "OIDC 回调与 Agent 下载地址以配置为准，请同步修改平台设置或配置后重启。",
            snapshot.PublicBaseUrl,
            panelOptions.NormalizedPublicBaseUrl());
    }
}

using (var seedScope = app.Services.CreateScope())
{
    await seedScope.ServiceProvider.GetRequiredService<Cardo.Apps.Services.AppPackageSeeder>()
        .SeedAsync(CancellationToken.None);
}

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<BreakGlassService>()
        .EnsureInitializedAsync(CancellationToken.None);
}

var webRoot = ResolveWebRoot(app);

if (useForwardedHeaders)
{
    app.UseForwardedHeaders();
}
app.UseMiddleware<RequestTraceMiddleware>();
app.UseMiddleware<BusinessErrorMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? string.Empty;
    var isAgentPath = context.Request.Path.StartsWithSegments("/agent/v1")
                      || context.Request.Path.StartsWithSegments("/server-agent/v1")
                      || path.StartsWith("/cardo.agent.v1.", StringComparison.OrdinalIgnoreCase);

    if (isAgentPath && context.Connection.LocalPort != agentPort)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await next();
});

if (webRoot is not null)
{
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = webRoot });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = webRoot });
}

app.UseRouting();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
app.UseMiddleware<ApiNoStoreMiddleware>();
app.UseMiddleware<RequestGuardMiddleware>();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapCardoHealth();
app.MapPanelAuthEndpoints();
app.MapControlSetupEndpoints();
app.MapIdentityProxyEndpoints();
app.MapControlPanelEndpoints();
app.MapCertificatesEndpoints();
app.MapGatewayControlEndpoints();
app.MapServerControlEndpoints();
app.MapAppEndpoints();
app.MapObservabilityEndpoints();
app.MapGrpcService<Cardo.Host.AgentProtocol.AgentControlGrpcRouter>();

// 未匹配的 API 路径返回 JSON 404，避免后续前端静态文件把 /api 请求渲染成页面。
app.Map("/api/{**rest}", (HttpContext context) => Results.Json(
    new ApiErrorResponse(
        "not_found",
        "接口不存在。",
        null,
        null,
        RequestTrace.GetOrCreate(context)),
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
        Path.Combine(app.Environment.ContentRootPath, "..", "..", "web", "dist", "panel"));
    return Directory.Exists(devPath) ? new PhysicalFileProvider(devPath) : null;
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

static X509Certificate2 LoadAgentCertificate(IConfiguration configuration, IWebHostEnvironment environment)
{
    var path = configuration["Platform:AgentCertificatePath"];
    var password = configuration["Platform:AgentCertificatePassword"] ?? string.Empty;

    if (string.IsNullOrWhiteSpace(path))
    {
        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException("非 Development 必须配置 Platform:AgentCertificatePath。");
        }

        path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Cardo",
            "agent",
            "server.pfx");
    }

    if (!File.Exists(path))
    {
        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException($"代理监听证书不存在：{path}。");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=cardo-agent-endpoint",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(
                X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
                false));
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(
                new OidCollection { new("1.3.6.1.5.5.7.3.1") },
                false));

        using var generated = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(2));

        File.WriteAllBytes(path, generated.Export(X509ContentType.Pfx, password));
    }

    return X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.Exportable);
}

static void ListenHttps(KestrelServerOptions options, string address, int port, X509Certificate2 certificate)
{
    var https = new HttpsConnectionAdapterOptions
    {
        ServerCertificate = certificate,
        ClientCertificateMode = ClientCertificateMode.AllowCertificate,
        ClientCertificateValidation = (_, _, _) => true,
        SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
    };

    void Configure(ListenOptions listen) => listen.UseHttps(https);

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

    throw new InvalidOperationException($"无法解析代理监听地址：{address}。");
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
        // 多实例同时启动时用咨询锁串行化迁移，避免并发 CREATE TABLE 互相冲突。
        await db.Database.OpenConnectionAsync();

        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(hashtext('cardo.schema.migrations'))");

            try
            {
                await db.Database.MigrateAsync();
                logger.LogInformation("数据库迁移检查完成。");
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(hashtext('cardo.schema.migrations'))");
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
    catch (Exception ex)
    {
        // 迁移失败一律显式告警并拒绝带病启动，避免端点全部 500 的“假启动”。
        logger.LogCritical(ex, "数据库迁移失败。");
        throw;
    }
}
