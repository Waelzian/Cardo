using System.Threading.RateLimiting;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace Mc609.Host.Infrastructure;

/// <summary>
/// 入口限流。全部按客户端 IP 固定窗口计数，状态放在进程内，不写数据库。
/// 面向账号的失败锁定由 users.failed_login_count 负责，两者互补。
/// </summary>
public static class RateLimiting
{
    public static IServiceCollection AddMc609RateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(RateLimitPolicies.Login, context =>
                FixedWindow(context, permitLimit: 30, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(RateLimitPolicies.MfaVerify, context =>
                FixedWindow(context, permitLimit: 20, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(RateLimitPolicies.PublicWrite, context =>
                FixedWindow(context, permitLimit: 10, window: TimeSpan.FromHours(1)));

            options.AddPolicy(RateLimitPolicies.InvitationAccept, context =>
                FixedWindow(context, permitLimit: 20, window: TimeSpan.FromHours(1)));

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
    {
        var key = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true,
        });
    }
}
