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

internal static class HostStaticFilesComposition
{
    public static PhysicalFileProvider? ResolveWebRoot(WebApplication app)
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

    public static async Task ServePanelAsync(HttpContext context, IFileInfo indexFile)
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
    }
}
