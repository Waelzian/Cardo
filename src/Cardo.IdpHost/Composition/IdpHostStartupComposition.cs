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

namespace Cardo.IdpHost.Composition;

internal static class IdpHostStartupComposition
{
    public static void ValidateConfiguration(WebApplication app)
    {
        var idpOptions = app.Services.GetRequiredService<IOptions<IdpOptions>>().Value;
        idpOptions.NormalizedIssuer(requireHttps: !app.Environment.IsDevelopment());

        if (string.IsNullOrWhiteSpace(idpOptions.InternalApiToken))
        {
            throw new InvalidOperationException(
                "Idp:InternalApiToken 未配置；请通过环境变量 Idp__InternalApiToken 注入内部 API 服务令牌。");
        }
    }

    public static async Task ApplyMigrationsAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Program");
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
}
