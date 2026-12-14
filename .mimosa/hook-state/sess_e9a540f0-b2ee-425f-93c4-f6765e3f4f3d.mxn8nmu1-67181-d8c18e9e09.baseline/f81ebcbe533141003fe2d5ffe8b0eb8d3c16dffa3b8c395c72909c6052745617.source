using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class ConsumerEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapConsumerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/consumers", ListConsumersAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/consumers", CreateConsumerAsync)
            .RequireAuthorization(Write);

        var consumers = app.MapGroup("/api/gateway/consumers");
        consumers.MapGet("/{id:guid}", GetConsumerAsync).RequireAuthorization(Read);
        consumers.MapPut("/{id:guid}", UpdateConsumerAsync).RequireAuthorization(Write);
        consumers.MapDelete("/{id:guid}", DeleteConsumerAsync).RequireAuthorization(Write);
        consumers.MapGet("/{id:guid}/credentials", ListCredentialsAsync).RequireAuthorization(Read);
        consumers.MapPost("/{id:guid}/credentials", CreateCredentialAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapDelete("/api/gateway/consumer-credentials/{id:guid}", RevokeCredentialAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/consumer-groups", ListGroupsAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/consumer-groups", CreateGroupAsync)
            .RequireAuthorization(Write);

        var groups = app.MapGroup("/api/gateway/consumer-groups");
        groups.MapGet("/{id:guid}", GetGroupAsync).RequireAuthorization(Read);
        groups.MapPut("/{id:guid}", UpdateGroupAsync).RequireAuthorization(Write);
        groups.MapDelete("/{id:guid}", DeleteGroupAsync).RequireAuthorization(Write);
    }

    private static async Task<IResult> ListConsumersAsync(
        Guid deploymentId,
        int? page,
        int? pageSize,
        string? search,
        ConsumerService consumers,
        CancellationToken cancellationToken)
        => Results.Ok(await consumers.ListAsync(
            deploymentId,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetConsumerAsync(
        Guid id,
        ConsumerService consumers,
        CancellationToken cancellationToken)
        => Results.Ok(await consumers.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateConsumerAsync(
        Guid deploymentId,
        CreateConsumerRequest request,
        HttpContext context,
        ConsumerService consumers,
        CancellationToken cancellationToken)
        => Results.Ok(await consumers.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateConsumerAsync(
        Guid id,
        UpdateConsumerRequest request,
        HttpContext context,
        ConsumerService consumers,
        CancellationToken cancellationToken)
        => Results.Ok(await consumers.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteConsumerAsync(
        Guid id,
        HttpContext context,
        ConsumerService consumers,
        CancellationToken cancellationToken)
    {
        await consumers.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListCredentialsAsync(
        Guid id,
        CredentialService credentials,
        CancellationToken cancellationToken)
        => Results.Ok(await credentials.ListAsync(id, cancellationToken));

    private static async Task<IResult> CreateCredentialAsync(
        Guid id,
        CreateCredentialRequest request,
        HttpContext context,
        CredentialService credentials,
        CancellationToken cancellationToken)
        => Results.Ok(await credentials.CreateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RevokeCredentialAsync(
        Guid id,
        HttpContext context,
        CredentialService credentials,
        CancellationToken cancellationToken)
        => Results.Ok(await credentials.RevokeAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ListGroupsAsync(
        Guid deploymentId,
        int? page,
        int? pageSize,
        string? search,
        ConsumerGroupService groups,
        CancellationToken cancellationToken)
        => Results.Ok(await groups.ListAsync(
            deploymentId,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetGroupAsync(
        Guid id,
        ConsumerGroupService groups,
        CancellationToken cancellationToken)
        => Results.Ok(await groups.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateGroupAsync(
        Guid deploymentId,
        ConsumerGroupUpsertRequest request,
        HttpContext context,
        ConsumerGroupService groups,
        CancellationToken cancellationToken)
        => Results.Ok(await groups.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateGroupAsync(
        Guid id,
        UpdateConsumerGroupRequest request,
        HttpContext context,
        ConsumerGroupService groups,
        CancellationToken cancellationToken)
        => Results.Ok(await groups.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteGroupAsync(
        Guid id,
        HttpContext context,
        ConsumerGroupService groups,
        CancellationToken cancellationToken)
    {
        await groups.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
