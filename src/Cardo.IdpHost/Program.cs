using Cardo.IdpHost.Infrastructure;
using Cardo.IdpHost.Composition;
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

var useForwardedHeaders = IdpHostServiceComposition.ConfigureFoundation(builder);
IdpHostKestrelComposition.Configure(builder);
IdpHostServiceComposition.ConfigureAuthentication(builder);

var app = builder.Build();
var portalRoot = IdpHostStaticFilesComposition.ResolvePortalRoot(app);

IdpHostStartupComposition.ValidateConfiguration(app);

await IdpHostStartupComposition.ApplyMigrationsAsync(app);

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
        await IdpHostStaticFilesComposition.ServePortalAsync(context, indexFile));
}

app.Run();
