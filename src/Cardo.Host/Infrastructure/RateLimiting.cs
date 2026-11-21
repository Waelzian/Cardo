using System.Threading.RateLimiting;
using Cardo.Shared;
using Microsoft.AspNetCore.RateLimiting;

namespace Cardo.Host.Infrastructure;

/// <summary>
/// 入口限流。全部按客户端 IP 固定窗口计数，状态放在进程内，不写数据库。
/// 面向账号的失败锁定由 users.failed_login_count 负责，两者互补。
/// </summary>
public static class RateLimiting
{
    public static IServiceCollection AddCardoRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    return GlobalWindow(context, "management-api", permitLimit: 600, window: TimeSpan.FromMinutes(1));
                }

                return RateLimitPartition.GetNoLimiter("unlimited");
            });

            options.AddPolicy(AccountRateLimitPolicies.Login, context =>
                FixedWindow(context, permitLimit: 30, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(AccountRateLimitPolicies.MfaVerify, context =>
                FixedWindow(context, permitLimit: 20, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(AccountRateLimitPolicies.StepUp, context =>
                SessionWindow(context, "step-up", permitLimit: 10, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(AccountRateLimitPolicies.PublicWrite, context =>
                FixedWindow(context, permitLimit: 20, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(OidcRateLimitPolicies.Authorize, context =>
                FixedWindow(context, permitLimit: 60, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(OidcRateLimitPolicies.Token, context =>
                FixedWindow(context, permitLimit: 120, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(OidcRateLimitPolicies.UserInfo, context =>
                FixedWindow(context, permitLimit: 120, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(OidcRateLimitPolicies.Consent, context =>
                FixedWindow(context, permitLimit: 30, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(OidcRateLimitPolicies.DeviceAuthorization, context =>
                FixedWindow(context, permitLimit: 10, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(OidcRateLimitPolicies.DeviceActivation, context =>
                FixedWindow(context, permitLimit: 20, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(OidcRateLimitPolicies.Revocation, context =>
                FixedWindow(context, permitLimit: 60, window: TimeSpan.FromMinutes(1)));

            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
                await context.HttpContext.Response.WriteAsync(
                    """{"code":"rate_limited","message":"操作过于频繁，请稍后再试。"}""",
                    cancellationToken);
            };
        });

        return services;
    }

    private static RateLimitPartition<string> FixedWindow(
        HttpContext context,
        int permitLimit,
        TimeSpan window)
        => Partition(ClientIp(context), permitLimit, window);

    private static RateLimitPartition<string> GlobalWindow(
        HttpContext context,
        string bucket,
        int permitLimit,
        TimeSpan window)
        => Partition($"{bucket}:{ClientIp(context)}", permitLimit, window);

    /// <summary>敏感操作再认证按"会话 + IP"计数；无会话时退化为仅按 IP。</summary>
    private static RateLimitPartition<string> SessionWindow(
        HttpContext context,
        string bucket,
        int permitLimit,
        TimeSpan window)
    {
        var sid = context.Request.Cookies[CardoDefaults.CookieName];
        var key = Guid.TryParse(sid, out var parsed)
            ? $"{bucket}:{parsed:D}:{ClientIp(context)}"
            : $"{bucket}:{ClientIp(context)}";

        return Partition(key, permitLimit, window);
    }

    private static RateLimitPartition<string> Partition(string key, int permitLimit, TimeSpan window)
        => RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true,
        });

    private static string ClientIp(HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
