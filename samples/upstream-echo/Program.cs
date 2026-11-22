using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);

var listenAddress = builder.Configuration["Echo:ListenAddress"] ?? "localhost";
var listenPort = int.TryParse(builder.Configuration["Echo:ListenPort"], out var parsed) ? parsed : 5090;
var instance = builder.Configuration["Echo:Instance"]
               ?? Environment.GetEnvironmentVariable("ECHO_INSTANCE")
               ?? "upstream-echo";

builder.WebHost.ConfigureKestrel(options =>
{
    if (string.Equals(listenAddress, "localhost", StringComparison.OrdinalIgnoreCase))
    {
        options.ListenLocalhost(listenPort);
    }
    else if (listenAddress is "0.0.0.0" or "*")
    {
        options.ListenAnyIP(listenPort);
    }
    else if (IPAddress.TryParse(listenAddress, out var ip))
    {
        options.Listen(ip, listenPort);
    }
    else
    {
        throw new InvalidOperationException($"无法解析 Echo:ListenAddress：{listenAddress}。");
    }
});

var app = builder.Build();

// 只用于 M1/M2 的本地验收：原样回显请求头，并解码 JWT 载荷供人工核对。
app.Map("/{**path}", (HttpContext context) =>
{
    var authorization = context.Request.Headers.Authorization.ToString();
    var token = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        ? authorization[7..].Trim()
        : null;

    return Results.Json(new
    {
        instance,
        method = context.Request.Method,
        path = context.Request.Path.Value,
        authorization,
        tokenKind = token is null ? "none" : token.StartsWith("eyJ", StringComparison.Ordinal) ? "jwt" : "opaque",
        jwt = DecodeJwt(token),
        headers = context.Request.Headers
            .ToDictionary(x => x.Key, x => x.Value.ToString(), StringComparer.OrdinalIgnoreCase),
    });
});

app.Run();

static object? DecodeJwt(string? token)
{
    if (token is null || !token.StartsWith("eyJ", StringComparison.Ordinal))
    {
        return null;
    }

    var parts = token.Split('.');
    if (parts.Length < 2)
    {
        return null;
    }

    try
    {
        return new
        {
            header = JsonSerializer.Deserialize<JsonElement>(DecodePart(parts[0])),
            payload = JsonSerializer.Deserialize<JsonElement>(DecodePart(parts[1])),
        };
    }
    catch (Exception)
    {
        return null;
    }
}

static string DecodePart(string value)
{
    var normalized = value.Replace('-', '+').Replace('_', '/');
    normalized = normalized.PadRight(normalized.Length + (4 - normalized.Length % 4) % 4, '=');
    return Encoding.UTF8.GetString(Convert.FromBase64String(normalized));
}
