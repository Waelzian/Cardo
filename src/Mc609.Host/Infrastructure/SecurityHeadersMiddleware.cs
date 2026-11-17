namespace Mc609.Host.Infrastructure;

/// <summary>
/// 全站安全响应头。HSTS 由入口 Caddy 负责；这里保证防嵌套、防 MIME 嗅探、
/// 不泄露 Referrer，并用 CSP 约束 SPA 的脚本与连接来源。
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    private const string ContentSecurityPolicy =
        "frame-ancestors 'none'; object-src 'none'; base-uri 'self'; form-action 'self'; "
        + "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; "
        + "img-src 'self' data: blob:; font-src 'self' data:; connect-src 'self'";

    private const string PermissionsPolicy =
        "camera=(), microphone=(), geolocation=(), payment=(), usb=()";

    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Frame-Options"] = "DENY";
        headers["X-Content-Type-Options"] = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Content-Security-Policy"] = ContentSecurityPolicy;
        headers["Permissions-Policy"] = PermissionsPolicy;

        return next(context);
    }
}