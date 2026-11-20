using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls("http://localhost:5091");

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// 仅本机验收使用：回显完整 Authorization，用于验证内部 JWT 有效期上界。
// 默认关闭，禁止在共享环境开启。
var revealAuthorization = app.Configuration.GetValue<bool>("Echo:RevealAuthorization");
const long MaxBodyBytes = 64 * 1024;

app.MapMethods(
    "/echo",
    ["GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"],
    async (HttpContext context) =>
    {
        // 请求体上限 64 KiB：带 Content-Length 的请求直接 413，chunked 请求靠特性兜底。
        if (context.Request.ContentLength is > MaxBodyBytes)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = MaxBodyBytes;

        using var reader = new StreamReader(context.Request.Body);
        var body = await reader.ReadToEndAsync(context.RequestAborted);
        var authorization = context.Request.Headers.Authorization.ToString();

        var cookieNames = context.Request.Cookies.Keys.OrderBy(name => name, StringComparer.Ordinal).ToList();
        var headers = context.Request.Headers
            .ToDictionary(
                header => header.Key,
                header => header.Key.Equals("Cookie", StringComparison.OrdinalIgnoreCase)
                    ? "(redacted, see cookies)"
                    : header.Value.ToString(),
                StringComparer.OrdinalIgnoreCase);

        return Results.Ok(new
        {
            method = context.Request.Method,
            path = context.Request.Path.Value,
            pathBase = context.Request.PathBase.Value,
            query = context.Request.QueryString.Value,
            authorizationPresent = !string.IsNullOrWhiteSpace(authorization),
            authorizationScheme = string.IsNullOrWhiteSpace(authorization)
                ? null
                : authorization.Split(' ', 2)[0],
            authorizationHint = string.IsNullOrWhiteSpace(authorization)
                ? null
                : authorization[..Math.Min(8, authorization.Length)],
            authorization = revealAuthorization && !string.IsNullOrWhiteSpace(authorization)
                ? authorization
                : null,
            contentType = context.Request.ContentType,
            cookies = cookieNames,
            body = body.Length > 2048 ? body[..2048] : body,
            headers,
        });
    });

app.MapGet("/status/401", () => Results.StatusCode(StatusCodes.Status401Unauthorized));
app.MapGet("/status/403", () => Results.StatusCode(StatusCodes.Status403Forbidden));

app.Run();
