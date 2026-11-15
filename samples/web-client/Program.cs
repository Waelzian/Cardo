using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;

var builder = WebApplication.CreateBuilder(args);

var authority = builder.Configuration["Oidc:Authority"] ?? "http://localhost:5080";
var clientId = builder.Configuration["Oidc:ClientId"] ?? "demo-web";
var resource = builder.Configuration["Oidc:Resource"] ?? "urn:mc609:resource:orders";
var scopes = (builder.Configuration["Oidc:Scopes"] ?? "openid profile email orders.read offline_access")
    .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var clientSecret = builder.Configuration["Oidc:ClientSecret"];

if (string.IsNullOrWhiteSpace(clientSecret))
{
    throw new InvalidOperationException(
        "缺少 Oidc:ClientSecret。请先启动 IdP 并设置环境变量 Oidc__ClientSecret，或使用 dotnet user-secrets。");
}

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        options.Cookie.Name = "mc609.sample";
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    })
    .AddOpenIdConnect(options =>
    {
        options.Authority = authority;
        options.ClientId = clientId;
        options.ClientSecret = clientSecret;
        options.ResponseType = "code";
        options.ResponseMode = "query";
        options.UsePkce = true;
        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.RequireHttpsMetadata = false;
        options.MapInboundClaims = false;
        options.CallbackPath = "/signin-oidc";
        options.SignedOutCallbackPath = "/signout-callback-oidc";
        options.SignedOutRedirectUri = "/";
        options.CorrelationCookie.SameSite = SameSiteMode.Lax;
        options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.NonceCookie.SameSite = SameSiteMode.Lax;
        options.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.TokenValidationParameters.NameClaimType = "name";

        options.Scope.Clear();
        foreach (var scope in scopes)
        {
            options.Scope.Add(scope);
        }

        // 业务 Scope 需要显式携带 resource；这是本平台的单资源令牌约定。
        options.Events.OnRedirectToIdentityProvider = context =>
        {
            context.ProtocolMessage.SetParameter("resource", resource);
            return Task.CompletedTask;
        };

        options.Events.OnRemoteFailure = context =>
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            context.Response.ContentType = "text/plain; charset=utf-8";
            context.Response.WriteAsync($"OIDC 认证失败：{context.Failure?.Message}");
            context.HandleResponse();
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddHttpClient("idp", client => client.BaseAddress = new Uri(authority));

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", async (HttpContext context) =>
{
    if (context.User.Identity?.IsAuthenticated != true)
    {
        return Results.Content(Page("MC609 OIDC 示例", """
            <h1>MC609 OIDC 示例客户端</h1>
            <p>这是一个标准的 ASP.NET Core OIDC 客户端，使用授权码 + PKCE 登录。</p>
            <p><a class="button" href="/login">使用 MC609 登录</a></p>
            <p class="muted">登录后会拿到 access token，并通过 userinfo 读取用户资料。</p>
            """), "text/html; charset=utf-8");
    }

    var accessToken = await context.GetTokenAsync("access_token");
    var refreshToken = await context.GetTokenAsync("refresh_token");
    var idToken = await context.GetTokenAsync("id_token");
    var encoder = HtmlEncoder.Default;

    var claims = string.Join(
        Environment.NewLine,
        context.User.Claims
            .OrderBy(x => x.Type)
            .Select(x => $"<tr><td><code>{encoder.Encode(x.Type)}</code></td><td>{encoder.Encode(x.Value)}</td></tr>"));

    var body = $"""
        <h1>已登录</h1>
        <p>欢迎，<strong>{encoder.Encode(context.User.Identity?.Name ?? context.User.FindFirst("sub")?.Value ?? "用户")}</strong>。</p>
        <p>
          <a class="button" href="/userinfo">调用 userinfo</a>
          <a class="button secondary" href="/logout">退出</a>
        </p>
        <h2>令牌</h2>
        <table>
          <tr><th>access token</th><td><code>{encoder.Encode(Truncate(accessToken))}</code></td></tr>
          <tr><th>refresh token</th><td>{(string.IsNullOrWhiteSpace(refreshToken) ? "未获取" : "已获取（离线访问）")}</td></tr>
          <tr><th>ID token</th><td><code>{encoder.Encode(Truncate(idToken))}</code></td></tr>
        </table>
        <h2>声明</h2>
        <table>{claims}</table>
        """;

    return Results.Content(Page("MC609 OIDC 示例", body), "text/html; charset=utf-8");
});

app.MapGet("/login", () =>
    Results.Challenge(new AuthenticationProperties { RedirectUri = "/" }, [OpenIdConnectDefaults.AuthenticationScheme]));

app.MapGet("/logout", (HttpContext context) =>
    Results.SignOut(
        new AuthenticationProperties { RedirectUri = "/" },
        [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));

app.MapGet("/userinfo", async (HttpContext context, IHttpClientFactory httpClientFactory) =>
{
    if (context.User.Identity?.IsAuthenticated != true)
    {
        return Results.Redirect("/login");
    }

    var accessToken = await context.GetTokenAsync("access_token");
    if (string.IsNullOrWhiteSpace(accessToken))
    {
        return Results.Content(Page("userinfo", "<h1>没有 access token</h1>"), "text/html; charset=utf-8");
    }

    var client = httpClientFactory.CreateClient("idp");
    using var request = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    using var response = await client.SendAsync(request);
    var payload = await response.Content.ReadAsStringAsync();
    var encoder = HtmlEncoder.Default;

    var body = $"""
        <h1>userinfo</h1>
        <p>HTTP {(int)response.StatusCode} {encoder.Encode(response.ReasonPhrase ?? string.Empty)}</p>
        <pre>{encoder.Encode(payload)}</pre>
        <p><a href="/">返回</a></p>
        """;

    return Results.Content(Page("userinfo", body), "text/html; charset=utf-8");
});

app.Run();

static string Truncate(string? value)
    => string.IsNullOrEmpty(value)
        ? string.Empty
        : value.Length <= 64 ? value : value[..64] + "…";

static string Page(string title, string body) => $$"""
    <!doctype html>
    <html lang="zh-CN">
    <head>
      <meta charset="utf-8">
      <meta name="viewport" content="width=device-width, initial-scale=1">
      <title>{{title}}</title>
      <style>
        :root { color-scheme: light; }
        body { margin: 0; min-height: 100vh; background: #f5f5f5; font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", "Microsoft YaHei", sans-serif; color: #1f1f1f; }
        main { width: min(920px, calc(100% - 32px)); margin: 40px auto; padding: 28px; background: #fff; border: 1px solid #e8e8e8; border-radius: 12px; box-sizing: border-box; }
        h1 { margin: 0 0 12px; font-size: 24px; }
        h2 { margin: 28px 0 10px; font-size: 17px; }
        p { line-height: 1.7; }
        .muted { color: #595959; }
        .button { display: inline-block; padding: 8px 16px; margin-right: 8px; border-radius: 6px; background: #1f6feb; color: #fff; text-decoration: none; }
        .button.secondary { background: #f0f0f0; color: #1f1f1f; }
        table { width: 100%; border-collapse: collapse; }
        th, td { padding: 8px; border-bottom: 1px solid #f0f0f0; text-align: left; vertical-align: top; }
        th { width: 180px; color: #595959; font-weight: 500; }
        code { background: #f5f5f5; padding: 2px 4px; border-radius: 4px; word-break: break-all; }
        pre { background: #f5f5f5; padding: 14px; border-radius: 8px; overflow: auto; white-space: pre-wrap; word-break: break-word; }
      </style>
    </head>
    <body>
      <main>{{body}}</main>
    </body>
    </html>
    """;
