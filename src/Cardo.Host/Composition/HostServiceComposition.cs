using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Apps;
using Cardo.Certificates;
using Cardo.ControlPanel;
using Cardo.Data;
using Cardo.GatewayControl;
using Cardo.GatewayControl.Security;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.Host.Composition;

internal static class HostServiceComposition
{
    public static void ConfigureFoundation(WebApplicationBuilder builder)
    {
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
            // 仓库内部分迁移采用手工维护 Snapshot，存在轻微元数据漂移时降级为告警而非阻断启动。
            options.ConfigureWarnings(w => w.Log(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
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
    }

    public static void ConfigureModules(WebApplicationBuilder builder)
    {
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
            .AddCheck<Cardo.Host.Infrastructure.HealthChecks.ObserverReadinessHealthCheck>("observer", tags: ["ready"])
            .AddCheck<Cardo.Host.Infrastructure.HealthChecks.RedisReadinessHealthCheck>("redis", tags: ["ready"])
            .AddCheck<Cardo.Platform.Health.BackgroundServiceHealthCheck>("background-services", tags: ["ready"]);
    }
}
