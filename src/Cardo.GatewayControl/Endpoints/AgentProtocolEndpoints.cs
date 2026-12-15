using System.Security.Claims;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>代理协议端点：只允许在代理监听端口访问；入网端点用一次性 token，其余用 mTLS。</summary>
public static class AgentProtocolEndpoints
{
    public static void MapAgentProtocolEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/agent/v1");

        // HTTP v1 保留一个发布周期，旧代理升级期间返回弃用提示。
        group.AddEndpointFilter(async (invocationContext, next) =>
        {
            var response = invocationContext.HttpContext.Response;
            response.OnStarting(() =>
            {
                response.Headers["Deprecation"] = "true";
                response.Headers["X-Cardo-Protocol-Successor"] =
                    "cardo.agent.v1.AgentControl/Session; protocolVersion=3";
                return Task.CompletedTask;
            });
            return await next(invocationContext);
        });

        group.MapPost("/enroll", EnrollAsync).AllowAnonymous();
        group.MapPost("/heartbeat", HeartbeatAsync).RequireAuthorization(CardoDefaults.AgentPolicy);
        group.MapPost("/commands/claim", ClaimAsync).RequireAuthorization(CardoDefaults.AgentPolicy);
        group.MapPost("/commands/{id:guid}/result", ResultAsync).RequireAuthorization(CardoDefaults.AgentPolicy);
        group.MapGet("/packages/{versionId:guid}", PackageAsync).RequireAuthorization(CardoDefaults.AgentPolicy);
        group.MapPost("/renew", RenewAsync).RequireAuthorization(CardoDefaults.AgentPolicy);
    }

    private static async Task<IResult> EnrollAsync(
        AgentEnrollmentRequest request,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
        => Results.Ok(await agents.EnrollAsync(request, cancellationToken));

    private static async Task<IResult> HeartbeatAsync(
        AgentHeartbeatRequest request,
        HttpContext context,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetEntityAsync(AgentId(context), cancellationToken);
        return Results.Ok(await agents.HeartbeatAsync(agent, request, cancellationToken));
    }

    private static async Task<IResult> ClaimAsync(
        AgentClaimRequest? request,
        HttpContext context,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetEntityAsync(AgentId(context), cancellationToken);
        var command = await agents.ClaimAsync(agent, request?.WaitSeconds ?? 20, cancellationToken);
        return command is null ? Results.NoContent() : Results.Ok(command);
    }

    private static async Task<IResult> ResultAsync(
        Guid id,
        AgentCommandResultRequest request,
        HttpContext context,
        GatewayAgentService agents,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetEntityAsync(AgentId(context), cancellationToken);
        var command = await agents.ReportResultAsync(agent, id, request, cancellationToken);

        if (command.InstallationId is not null)
        {
            await installations.HandleCommandResultAsync(command, cancellationToken);
        }

        return Results.Ok(new { status = command.Status });
    }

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

    private static async Task<IResult> RenewAsync(
        AgentRenewRequest request,
        HttpContext context,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetEntityAsync(AgentId(context), cancellationToken);
        return Results.Ok(await agents.RenewAsync(agent, request.CsrPem, cancellationToken));
    }

    private static Guid AgentId(HttpContext context)
        => Guid.TryParse(context.User.FindFirstValue(CardoDefaults.AgentIdClaim), out var id)
            ? id
            : throw new InvalidOperationException("代理身份缺失。");
}
