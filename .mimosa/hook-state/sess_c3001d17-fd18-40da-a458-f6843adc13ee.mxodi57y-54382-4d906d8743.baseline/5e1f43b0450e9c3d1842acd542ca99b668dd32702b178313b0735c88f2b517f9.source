using Cardo.Certificates.Contracts;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Certificates.Endpoints;

public static class CertificateIssuerEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.PlatformSettingsRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.PlatformSettingsWrite);

    public static void MapCertificateIssuerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/control/certificate-issuers");

        group.MapGet(string.Empty, ListAsync).RequireAuthorization(Read);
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

        group.MapPost("/{id:guid}/test", TestAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        CertificateIssuerService issuers,
        CancellationToken cancellationToken)
        => Results.Ok(await issuers.ListAsync(cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        CertificateIssuerService issuers,
        CancellationToken cancellationToken)
        => Results.Ok(await issuers.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        CertificateIssuerUpsertRequest request,
        HttpContext context,
        CertificateIssuerService issuers,
        CancellationToken cancellationToken)
        => Results.Ok(await issuers.CreateAsync(
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateCertificateIssuerRequest request,
        HttpContext context,
        CertificateIssuerService issuers,
        CancellationToken cancellationToken)
        => Results.Ok(await issuers.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        CertificateIssuerService issuers,
        CancellationToken cancellationToken)
    {
        await issuers.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> TestAsync(
        Guid id,
        CertificateIssuerService issuers,
        CertificateIssuerTestService tester,
        CancellationToken cancellationToken)
        => Results.Ok(await tester.TestAsync(id, cancellationToken));
}
