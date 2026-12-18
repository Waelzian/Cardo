using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Apps;
using Cardo.Certificates;
using Cardo.ControlPanel;
using Cardo.Data;
using Cardo.GatewayControl;
using Cardo.Host.Composition;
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

HostServiceComposition.ConfigureFoundation(builder);

var agentPort = HostKestrelComposition.Configure(builder);

HostServiceComposition.ConfigureModules(builder);
HostAuthenticationComposition.Configure(builder);

var app = builder.Build();

var panelOptions = HostStartupComposition.ValidateConfiguration(app);

await HostStartupComposition.ApplyMigrationsAsync(app);
await HostStartupComposition.VerifyPlatformSettingsAsync(app, panelOptions);
await HostStartupComposition.SeedPackagesAsync(app);
await HostStartupComposition.InitializeBreakGlassAsync(app);

var webRoot = HostStaticFilesComposition.ResolveWebRoot(app);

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

    var onAgentPort = context.Connection.LocalPort == agentPort;

    if ((onAgentPort && !isAgentPath)
        || (!onAgentPort && isAgentPath))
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
app.UseMiddleware<EnvironmentContextMiddleware>();

app.MapCardoHealth();
app.MapPanelAuthEndpoints();
app.MapBreakGlassAdminEndpoints();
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
        await HostStaticFilesComposition.ServePanelAsync(context, indexFile));
}

app.Run();
