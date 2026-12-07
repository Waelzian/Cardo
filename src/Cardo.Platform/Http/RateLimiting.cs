using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Threading.RateLimiting;
using Cardo.Shared;

namespace Cardo.Platform.Http;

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
                GlobalWindow(context, "step-up", permitLimit: 10, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(AccountRateLimitPolicies.PublicWrite, context =>
                FixedWindow(context, permitLimit: 20, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(AccountRateLimitPolicies.Accounts, context =>
                FixedWindow(context, permitLimit: 60, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(AccountRateLimitPolicies.SetupTestEmail, context =>
                FixedWindow(context, permitLimit: 3, window: TimeSpan.FromMinutes(1)));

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

            options.AddPolicy(ServerRateLimitPolicies.CommandCreate, context =>
                FixedWindow(context, permitLimit: 30, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(ServerRateLimitPolicies.TaskCreate, context =>
                FixedWindow(context, permitLimit: 10, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(ServerRateLimitPolicies.FileUpload, context =>
                FixedWindow(context, permitLimit: 20, window: TimeSpan.FromMinutes(1)));

            options.AddPolicy(ServerRateLimitPolicies.TerminalTicket, context =>
                FixedWindow(context, permitLimit: 30, window: TimeSpan.FromMinutes(1)));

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

    /// <summary>
    /// 敏感操作再认证按 IP 计数。不能使用客户端 Cookie 作为键：未校验的会话值可被
    /// 每次请求轮换，等价于无限桶；服务端已按会话行做再认证窗口校验。
    /// </summary>
    private static RateLimitPartition<string> SessionWindow(
        HttpContext context,
        string bucket,
        int permitLimit,
        TimeSpan window)
        => Partition($"{bucket}:{ClientIp(context)}", permitLimit, window);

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
