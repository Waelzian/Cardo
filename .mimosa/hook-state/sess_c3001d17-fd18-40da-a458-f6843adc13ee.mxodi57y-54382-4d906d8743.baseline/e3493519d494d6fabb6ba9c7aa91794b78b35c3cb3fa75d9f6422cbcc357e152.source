using Cardo.Certificates.Contracts;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Certificates.Endpoints;

public static class CertificateEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.CertificatesRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.CertificatesWrite);

    public static void MapCertificateCenterEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/certificates");

        group.MapGet(string.Empty, ListAsync).RequireAuthorization(Read);
        group.MapGet("/summary", SummaryAsync).RequireAuthorization(Read);
        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/renew", RenewAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapGet("/{id:guid}/bindings", BindingsAsync).RequireAuthorization(Read);
    }

    private static async Task<IResult> ListAsync(
        string? source,
        string? status,
        int? page,
        int? pageSize,
        string? search,
        CertificateInventoryQueryService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.ListAsync(
            source,
            status,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> SummaryAsync(
        CertificateInventoryQueryService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.GetSummaryAsync(cancellationToken));

    private static async Task<IResult> CreateAsync(
        CertificateUpsertRequest request,
        HttpContext context,
        CertificateInventoryService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.CreateAsync(
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        CertificateInventoryService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.GetAsync(id, cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateCertificateRequest request,
        HttpContext context,
        CertificateInventoryService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        CertificateInventoryService certificates,
        CancellationToken cancellationToken)
    {
        await certificates.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RenewAsync(
        Guid id,
        HttpContext context,
        CertificateInventoryService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.RenewAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> BindingsAsync(
        Guid id,
        CertificateInventoryQueryService certificates,
        CancellationToken cancellationToken)
        => Results.Ok(await certificates.GetBindingsAsync(id, cancellationToken));
}
