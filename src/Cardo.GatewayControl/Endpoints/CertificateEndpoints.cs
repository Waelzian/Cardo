using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class CertificateEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapCertificateEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/certificates", ListAsync)
            .RequireAuthorization(Read);
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/certificates/summary", SummaryAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/certificates", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        var group = app.MapGroup("/api/gateway/certificates");
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapGet("/{id:guid}/usage", UsageAsync).RequireAuthorization(Read);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/renew", RenewAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        string? usage,
        string? source,
        string? status,
        int? page,
        int? pageSize,
        string? search,
        CertificateService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.ListAsync(
            deploymentId,
            usage,
            source,
            status,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> SummaryAsync(
        Guid deploymentId,
        CertificateSummaryService summaries,
        CancellationToken cancellationToken)
        => Results.Ok(await summaries.GetAsync(deploymentId, cancellationToken));

    private static async Task<IResult> UsageAsync(
        Guid id,
        CertificateUsageService usage,
        CancellationToken cancellationToken)
        => Results.Ok(await usage.AnalyzeAsync(id, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        CertificateService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        CertificateUpsertRequest request,
        HttpContext context,
        CertificateService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateCertificateRequest request,
        HttpContext context,
        CertificateService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RenewAsync(
        Guid id,
        HttpContext context,
        CertificateService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.RenewAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        CertificateService certificates,
        CancellationToken cancellationToken)
    {
        await certificates.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
