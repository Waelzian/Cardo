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

internal static class IdpHostStaticFilesComposition
{
    public static PhysicalFileProvider? ResolvePortalRoot(WebApplication app)
    {
        var configured = app.Configuration["Web:PortalDistPath"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var configuredPath = Path.GetFullPath(configured);
            return Directory.Exists(configuredPath) ? new PhysicalFileProvider(configuredPath) : null;
        }

        // dotnet publish 把门户构建复制到 wwwroot；dotnet run 读取仓库构建产物。
        var webRoot = app.Environment.WebRootPath;
        if (!string.IsNullOrWhiteSpace(webRoot) && File.Exists(Path.Combine(webRoot, "index.html")))
        {
            return new PhysicalFileProvider(webRoot);
        }

        var devPath = Path.GetFullPath(
            Path.Combine(app.Environment.ContentRootPath, "..", "..", "web", "dist", "portal"));
        return Directory.Exists(devPath) ? new PhysicalFileProvider(devPath) : null;
    }

    public static async Task ServePortalAsync(HttpContext context, IFileInfo indexFile)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        if (!IsPortalPath(path)
            || path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase)
            || Path.HasExtension(path))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.SendFileAsync(indexFile);
    }

    private static bool IsPortalPath(string path)
    {
        if (path is "" or "/")
        {
            return true;
        }

        string[] prefixes =
        [
            "/login",
            "/select-account",
            "/step-up",
            "/consent",
            "/device",
            "/register",
            "/verify-email",
            "/invite",
            "/account",
        ];

        return prefixes.Any(prefix =>
            path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));
    }
}
