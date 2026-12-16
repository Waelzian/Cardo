using System.Security.Claims;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>代理协议端点：只允许在代理监听端口访问；入网端点用一次性 token，其余用 mTLS。</summary>
public static class AgentProtocolEndpoints
{
    public static void MapAgentProtocolEndpoints(this IEndpointRouteBuilder app)
    {
        // /agent/v1 只保留 HTTP 引导与制品端点：
        //   enroll  —— 网关代理一次性 token 入网（gRPC 会话建立前的引导步骤）
        //   packages —— gRPC 命令执行期间按命令 ID 下载插件包
        // 运行时心跳、命令领取/结果、续期全部走 AgentControl gRPC。
        var group = app.MapGroup("/agent/v1");

        group.MapPost("/enroll", EnrollAsync)
            .AllowAnonymous()
            .RequireRateLimiting(AccountRateLimitPolicies.PublicWrite);
        group.MapGet("/packages/{versionId:guid}", PackageAsync).RequireAuthorization(CardoDefaults.AgentPolicy);
    }

    private static async Task<IResult> EnrollAsync(
        AgentEnrollmentRequest request,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
        => Results.Ok(await agents.EnrollAsync(request, cancellationToken));

    private static async Task<IResult> PackageAsync(
        Guid versionId,
        Guid commandId,
        HttpContext context,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetEntityAsync(AgentId(context), cancellationToken);
        var (archive, fileName) = await agents.DownloadPackageAsync(
            agent,
            versionId,
            commandId,
            cancellationToken);

        return Results.File(archive, "application/gzip", fileName);
    }

    private static Guid AgentId(HttpContext context)
        => Guid.TryParse(context.User.FindFirstValue(CardoDefaults.AgentIdClaim), out var id)
            ? id
            : throw new InvalidOperationException("代理身份缺失。");
}
