using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class GatewayAgentEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapGatewayAgentEndpoints(this IEndpointRouteBuilder app)
    {
        var agents = app.MapGroup("/api/gateway/agents");
        agents.MapGet("/enrollment-info", EnrollmentInfoAsync).RequireAuthorization(Read);
        agents.MapGet("/ca", CaAsync).RequireAuthorization(Read);
        agents.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        agents.MapPost("/{id:guid}/drain", DrainAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        agents.MapDelete("/{id:guid}", RevokeAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        var deploymentAgents = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/agents");
        deploymentAgents.MapGet("", ListAsync).RequireAuthorization(Read);
        deploymentAgents.MapPost("/enrollment-tokens", CreateTokenAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
        => Results.Ok(await agents.ListAsync(deploymentId, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
        => Results.Ok(await agents.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateTokenAsync(
        Guid deploymentId,
        HttpContext context,
        GatewayAgentService agents,
        CancellationToken cancellationToken,
        AgentEnrollmentTokenRequest? request = null)
        => Results.Ok(await agents.CreateEnrollmentTokenAsync(
            deploymentId,
            request?.InstanceId,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DrainAsync(
        Guid id,
        HttpContext context,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
    {
        await agents.DrainAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeAsync(
        Guid id,
        HttpContext context,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
    {
        await agents.RevokeAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static IResult EnrollmentInfoAsync(GatewayAgentCertificateService certificates)
        => Results.Ok(certificates.GetEnrollmentInfo());

    private static async Task<IResult> CaAsync(
        GatewayAgentCertificateService certificates,
        CancellationToken cancellationToken)
        => Results.Text(await certificates.GetCaPemAsync(cancellationToken), "application/x-pem-file");
}
