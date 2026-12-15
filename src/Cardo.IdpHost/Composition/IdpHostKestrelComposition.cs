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

internal static class IdpHostKestrelComposition
{
    public static void Configure(WebApplicationBuilder builder)
    {
        var listenPort = ParsePort(builder.Configuration["Idp:ListenPort"], 5081, "Idp:ListenPort");
        var listenAddress = builder.Configuration["Idp:ListenAddress"] ?? "127.0.0.1";

        builder.WebHost.ConfigureKestrel(options =>
        {
            Listen(options, listenAddress, listenPort);
        });
    }

    private static int ParsePort(string? value, int fallback, string key)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return int.TryParse(value, out var port) && port is >= 1 and <= 65535
            ? port
            : throw new InvalidOperationException($"{key} 必须在 1 到 65535 之间。");
    }

    private static void Listen(KestrelServerOptions options, string address, int port)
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

        throw new InvalidOperationException($"无法解析 IdP 监听地址：{address}。");
    }
}
