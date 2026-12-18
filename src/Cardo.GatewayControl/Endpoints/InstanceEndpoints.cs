using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>网关实例与端点管理；部署级 AdminUrl 由主实例端点投影维护。</summary>
public static class InstanceEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapInstanceEndpoints(this IEndpointRouteBuilder app)
    {
        var deploymentInstances = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/instances");
        deploymentInstances.MapGet("", ListAsync).RequireAuthorization(Read);
        deploymentInstances.MapPost("", CreateAsync).RequireAuthorization(Write);

        var instances = app.MapGroup("/api/gateway/instances");
        instances.MapGet("/{id:guid}/capabilities", GetCapabilitiesAsync).RequireAuthorization(Read);
        instances.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Write);
        instances.MapPost("/{id:guid}/enrollment-command", CreateEnrollmentCommandAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        instances.MapPost("/{id:guid}/sidecar/retry", RetrySidecarAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        instances.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        GatewayInstanceService instances,
        CancellationToken cancellationToken)
        => Results.Ok(await instances.ListAsync(deploymentId, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        GatewayInstanceInput request,
        HttpContext context,
        GatewayInstanceService instances,
        CancellationToken cancellationToken)
        => Results.Ok(await instances.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> GetCapabilitiesAsync(
        Guid id,
        GatewayInstanceCapabilityService capabilities,
        CancellationToken cancellationToken)
        => Results.Ok(await capabilities.GetAsync(id, cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        GatewayInstanceInput request,
        HttpContext context,
        GatewayInstanceService instances,
        CancellationToken cancellationToken)
        => Results.Ok(await instances.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        GatewayInstanceService instances,
        CancellationToken cancellationToken)
    {
        await instances.DeleteAsync(
            id,
            ActorContext.From(context),
            cancellationToken);

        return Results.NoContent();
    }

    /// <summary>生成绑定该实例的一次性入网 token 与命令；external 或未就绪的 sidecar 实例可用作兜底。</summary>
    private static async Task<IResult> CreateEnrollmentCommandAsync(
        Guid id,
        HttpContext context,
        GatewayInstanceService instances,
        GatewayAgentService agents,
        CancellationToken cancellationToken)
    {
        var instance = await instances.GetAsync(id, cancellationToken);

        if (instance.AgentMode is not (GatewayAgentModes.External or GatewayAgentModes.Sidecar))
        {
            throw BusinessErrorException.Conflict(
                "agent_mode_not_external",
                "该实例的 Agent 模式不支持代理入网。");
        }

        if (instance.AgentId is not null)
        {
            throw BusinessErrorException.Conflict(
                "gateway_instance_already_bound",
                "该实例已绑定代理，无需重复入网。");
        }

        var token = await agents.CreateEnrollmentTokenAsync(
            instance.DeploymentId,
            instance.Id,
            ActorContext.From(context),
            cancellationToken);

        return Results.Ok(new GatewayInstanceEnrollmentCommand(
            GatewayEnrollmentCommandBuilder.Build(instance, token),
            token.Token,
            token.ExpiresAt,
            token.PanelUrl,
            token.ServerCertificateSha256));
    }

    private static async Task<IResult> RetrySidecarAsync(
        Guid id,
        HttpContext context,
        GatewaySidecarEnrollmentService sidecar,
        CancellationToken cancellationToken)
        => Results.Ok(await sidecar.RetryInstanceAsync(
            id,
            ActorContext.From(context),
            cancellationToken));
}
