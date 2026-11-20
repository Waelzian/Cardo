using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// 本机验收固定端口；与阶段 4 端口表一致，避免依赖 --urls 或 launchSettings。
builder.WebHost.UseUrls("http://localhost:5090");

var issuer = builder.Configuration["InternalJwt:Issuer"]
             ?? throw new InvalidOperationException("缺少 InternalJwt:Issuer。");
var audience = builder.Configuration["InternalJwt:Audience"]
               ?? throw new InvalidOperationException("缺少 InternalJwt:Audience。");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = issuer;
        options.Audience = audience;
        options.RequireHttpsMetadata = false;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = ["RS256"],
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// 受保护资源：只接受网关签发的内部 JWT。业务系统在此基础上再按 sub 做自己的授权。
app.MapGet("/api/me", (ClaimsPrincipal user) =>
{
    var groups = user.FindAll("groups").Select(claim => claim.Value).ToList();

    return Results.Ok(new
    {
        sub = user.FindFirstValue("sub"),
        sid = user.FindFirstValue("sid"),
        azp = user.FindFirstValue("azp"),
        scope = user.FindFirstValue("scope"),
        jti = user.FindFirstValue("jti"),
        email = user.FindFirstValue("email"),
        emailVerified = bool.TryParse(user.FindFirstValue("email_verified"), out var verified)
            ? verified
            : (bool?)null,
        groups,
        groupsTruncated = bool.TryParse(user.FindFirstValue("groups_truncated"), out var truncated)
            ? truncated
            : (bool?)null,
        iss = user.FindFirstValue("iss"),
        aud = user.FindFirstValue("aud"),
    });
}).RequireAuthorization();

// 业务侧 Scope 检查示范：网关的必需 Scope 校验是路由级 ALL-of，
// 业务服务仍应按自身规则对 scope 声明做拆分检查。
const string OrdersReadScope = "orders.read";
app.MapGet("/api/orders", (ClaimsPrincipal user) =>
{
    var granted = (user.FindFirstValue("scope") ?? string.Empty)
        .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToHashSet(StringComparer.Ordinal);

    if (!granted.Contains(OrdersReadScope))
    {
        return Results.Text(
            string.Empty,
            statusCode: StatusCodes.Status403Forbidden);
    }

    return Results.Ok(new
    {
        sub = user.FindFirstValue("sub"),
        scope = user.FindFirstValue("scope"),
        message = "该令牌具备 orders.read，业务侧 Scope 检查通过。",
    });
}).RequireAuthorization();

// 回显服务：用于阶段 4 网关验收中观察 Authorization 是否被剥离。
// 不回显令牌明文，只说明是否存在以及前缀。
const long MaxEchoBodyBytes = 64 * 1024;
app.MapMethods("/echo", ["GET", "POST", "PUT", "PATCH", "DELETE"], async (HttpContext context) =>
{
    if (context.Request.ContentLength is > MaxEchoBodyBytes)
    {
        return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    }

    context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = MaxEchoBodyBytes;

    using var reader = new StreamReader(context.Request.Body);
    var body = await reader.ReadToEndAsync(context.RequestAborted);
    var authorization = context.Request.Headers.Authorization.ToString();

    return Results.Ok(new
    {
        method = context.Request.Method,
        path = context.Request.Path.Value,
        query = context.Request.QueryString.Value,
        authorizationPresent = !string.IsNullOrWhiteSpace(authorization),
        authorizationScheme = string.IsNullOrWhiteSpace(authorization)
            ? null
            : authorization.Split(' ', 2)[0],
        contentType = context.Request.ContentType,
        body = body.Length > 2048 ? body[..2048] : body,
        headers = context.Request.Headers
            .Where(header => !string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(header => header.Key, header => header.Value.ToString()),
    });
});

app.Run();
