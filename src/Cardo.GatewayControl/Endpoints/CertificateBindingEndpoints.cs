using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class CertificateBindingEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);
    private static readonly string CertificateWrite = PermissionPolicies.For(CardoPermissions.CertificatesWrite);

    public static void MapCertificateBindingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/certificate-bindings", ListAsync)
            .RequireAuthorization(Read);
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/certificate-bindings/summary", SummaryAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/certificate-bindings", CreateAsync)
            .RequireAuthorization(Write, CertificateWrite)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        var group = app.MapGroup("/api/gateway/certificate-bindings");
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapGet("/{id:guid}/usage", UsageAsync).RequireAuthorization(Read);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write, CertificateWrite)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write, CertificateWrite)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        string? usage,
        string? status,
        string? source,
        int? page,
        int? pageSize,
        string? search,
        GatewayCertificateBindingService bindings,
        CancellationToken cancellationToken)
        => Results.Ok(await bindings.ListAsync(
            deploymentId,
            usage,
            status,
            source,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> SummaryAsync(
        Guid deploymentId,
        GatewayCertificateBindingService bindings,
        CancellationToken cancellationToken)
        => Results.Ok(await bindings.GetSummaryAsync(deploymentId, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        CertificateBindingUpsertRequest request,
        HttpContext context,
        GatewayCertificateBindingService bindings,
        CancellationToken cancellationToken)
        => Results.Ok(await bindings.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        GatewayCertificateBindingService bindings,
        CancellationToken cancellationToken)
        => Results.Ok(await bindings.GetAsync(id, cancellationToken));

    private static async Task<IResult> UsageAsync(
        Guid id,
        GatewayCertificateBindingService bindings,
        CancellationToken cancellationToken)
        => Results.Ok(await bindings.GetUsageAsync(id, cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateCertificateBindingRequest request,
        HttpContext context,
        GatewayCertificateBindingService bindings,
        CancellationToken cancellationToken)
        => Results.Ok(await bindings.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        GatewayCertificateBindingService bindings,
        CancellationToken cancellationToken)
    {
        await bindings.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
