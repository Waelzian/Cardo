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

internal static class HostStartupComposition
{
    public static PanelOptions ValidateConfiguration(WebApplication app)
    {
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

        return panelOptions;
    }

    public static async Task ApplyMigrationsAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Program");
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

    public static async Task VerifyPlatformSettingsAsync(WebApplication app, PanelOptions panelOptions)
    {
        using var consistencyScope = app.Services.CreateScope();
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

    public static async Task SeedPackagesAsync(WebApplication app)
    {
        using var seedScope = app.Services.CreateScope();
        await seedScope.ServiceProvider.GetRequiredService<Cardo.Apps.Services.AppPackageSeeder>()
            .SeedAsync(CancellationToken.None);
    }

    public static async Task InitializeBreakGlassAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BreakGlassService>()
            .EnsureInitializedAsync(CancellationToken.None);
    }
}
