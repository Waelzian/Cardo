using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class PluginPackEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapPluginPackEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/plugin-packs");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/import", ImportAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        group.MapPost("/upload", UploadAsync)
            .DisableAntiforgery()
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapGet("/{id:guid}/versions", ListVersionsAsync).RequireAuthorization(Read);
        group.MapGet("/{id:guid}/versions/{versionId:guid}", GetVersionAsync).RequireAuthorization(Read);
        group.MapPost("/{id:guid}/versions/{versionId:guid}/approve", ApproveAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/versions/{versionId:guid}/revoke", RevokeAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}/versions/{versionId:guid}", DeleteVersionAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapGet("/{id:guid}/versions/{versionId:guid}/archive", DownloadArchiveAsync)
            .RequireAuthorization(Read);
        group.MapGet("/{id:guid}/versions/{versionId:guid}/bundle", DownloadBundleAsync)
            .RequireAuthorization(Read);

        var keys = app.MapGroup("/api/gateway/plugin-signing-keys");
        keys.MapGet("", ListKeysAsync).RequireAuthorization(Read);
        keys.MapPost("", CreateKeyAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        keys.MapDelete("/{id:guid}", DisableKeyAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.ListAsync(cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        PluginPackUpsertRequest request,
        HttpContext context,
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.CreateAsync(request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        PluginPackUpsertRequest request,
        HttpContext context,
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.UpdateAsync(id, request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        PluginPackService packs,
        CancellationToken cancellationToken)
    {
        await packs.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ImportAsync(
        PluginPackImportRequest request,
        HttpContext context,
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.ImportAsync(request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> UploadAsync(
        HttpContext context,
        PluginPackVersionService versions,
        CancellationToken cancellationToken)
    {
        if (!context.Request.HasFormContentType)
        {
            throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                "plugin_pack_archive_missing",
                "请上传 tar.gz 文件。");
        }

        var form = await context.Request.ReadFormAsync(cancellationToken);
        var file = form.Files["file"];

        if (file is null || file.Length == 0)
        {
            throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                "plugin_pack_archive_missing",
                "请上传 tar.gz 文件。");
        }

        Guid? packId = null;
        var packIdText = form["packId"].FirstOrDefault();

        if (!string.IsNullOrWhiteSpace(packIdText))
        {
            packId = Guid.TryParse(packIdText, out var parsed)
                ? parsed
                : throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                    "plugin_pack_manifest_invalid",
                    "packId 格式不正确。");
        }

        await using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken);
        var result = await versions.UploadAsync(
            packId,
            file.FileName,
            buffer.ToArray(),
            ActorContext.From(context),
            cancellationToken);

        return Results.Ok(result);
    }

    private static async Task<IResult> ListVersionsAsync(
        Guid id,
        PluginPackVersionService versions,
        CancellationToken cancellationToken)
        => Results.Ok(await versions.ListAsync(id, cancellationToken));

    private static async Task<IResult> GetVersionAsync(
        Guid id,
        Guid versionId,
        PluginPackVersionService versions,
        CancellationToken cancellationToken)
        => Results.Ok(await versions.GetAsync(id, versionId, cancellationToken));

    private static async Task<IResult> ApproveAsync(
        Guid id,
        Guid versionId,
        HttpContext context,
        PluginPackVersionService versions,
        CancellationToken cancellationToken)
        => Results.Ok(await versions.ApproveAsync(id, versionId, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> RevokeAsync(
        Guid id,
        Guid versionId,
        HttpContext context,
        PluginPackVersionService versions,
        CancellationToken cancellationToken)
        => Results.Ok(await versions.RevokeAsync(id, versionId, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> DeleteVersionAsync(
        Guid id,
        Guid versionId,
        HttpContext context,
        PluginPackVersionService versions,
        CancellationToken cancellationToken)
    {
        await versions.DeleteAsync(id, versionId, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> DownloadArchiveAsync(
        Guid id,
        Guid versionId,
        PluginPackVersionService versions,
        CancellationToken cancellationToken)
    {
        var (archive, fileName) = await versions.ReadArchiveAsync(id, versionId, cancellationToken);
        return Results.File(archive, "application/gzip", fileName);
    }

    private static async Task<IResult> DownloadBundleAsync(
        Guid id,
        Guid versionId,
        Guid deploymentId,
        PluginBundleService bundles,
        CancellationToken cancellationToken)
    {
        var (bundle, fileName) = await bundles.BuildPluginBundleAsync(
            id,
            versionId,
            deploymentId,
            cancellationToken);
        return Results.File(bundle, "application/gzip", fileName);
    }

    private static async Task<IResult> ListKeysAsync(
        PluginSigningKeyService keys,
        CancellationToken cancellationToken)
        => Results.Ok(await keys.ListAsync(cancellationToken));

    private static async Task<IResult> CreateKeyAsync(
        PluginSigningKeyCreateRequest request,
        HttpContext context,
        PluginSigningKeyService keys,
        CancellationToken cancellationToken)
        => Results.Ok(await keys.CreateAsync(request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> DisableKeyAsync(
        Guid id,
        HttpContext context,
        PluginSigningKeyService keys,
        CancellationToken cancellationToken)
    {
        await keys.DisableAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
