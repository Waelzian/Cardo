using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Apps.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Apps.Endpoints;

/// <summary>应用商店目录、发布、Compose 导入与签名公钥。</summary>
public static class AppPackageEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.AppsRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.AppsWrite);

    public static void MapAppPackageEndpoints(this IEndpointRouteBuilder app)
    {
        var packages = app.MapGroup("/api/apps/packages");
        packages.MapGet(string.Empty, ListAsync).RequireAuthorization(Read);
        packages.MapGet("/summary", SummaryAsync).RequireAuthorization(Read);
        packages.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        packages.MapGet("/{id:guid}/versions/{versionId:guid}", GetVersionAsync).RequireAuthorization(Read);
        packages.MapGet("/signing-key", GetSigningKeyAsync).RequireAuthorization(Read);
        packages.MapPost(string.Empty, PublishAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        packages.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        packages.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        packages.MapPost("/import/compose", ImportComposeAsync).RequireAuthorization(Write);
    }

    private static async Task<IResult> ListAsync(
        string? search,
        bool? system,
        int? page,
        int? pageSize,
        AppPackageService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(
            search,
            system,
            page ?? 1,
            pageSize ?? 25,
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        AppPackageService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetAsync(id, cancellationToken));

    private static async Task<IResult> SummaryAsync(
        AppPackageService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.SummaryAsync(cancellationToken));

    private static async Task<IResult> GetVersionAsync(
        Guid id,
        Guid versionId,
        AppPackageService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetVersionAsync(id, versionId, cancellationToken));

    private static async Task<IResult> GetSigningKeyAsync(
        AppPackageService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetSigningKeyAsync(cancellationToken));

    private static async Task<IResult> PublishAsync(
        AppPackagePublishRequest request,
        HttpContext context,
        AppPackageService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.PublishAsync(
            request,
            AppActor.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        AppPackageUpdateRequest request,
        HttpContext context,
        AppPackageService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.UpdateAsync(
            id,
            request,
            AppActor.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        AppPackageService service,
        CancellationToken cancellationToken)
    {
        await service.DeleteAsync(id, AppActor.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static IResult ImportComposeAsync(
        ComposeImportRequest request,
        ComposeImportService service)
        => Results.Ok(service.Import(request));
}
