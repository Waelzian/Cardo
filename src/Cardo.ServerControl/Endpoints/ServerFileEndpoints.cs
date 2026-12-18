using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Endpoints;

/// <summary>受控文件浏览、分块上传/下载与目录操作。</summary>
public static class ServerFileEndpoints
{
    private static readonly string Files = PermissionPolicies.For(CardoPermissions.ServersFiles);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.ServersWrite);

    public static void MapServerFileEndpoints(this IEndpointRouteBuilder app)
    {
        var servers = app.MapGroup("/api/servers");

        servers.MapGet("/{id:guid}/files", ListAsync).RequireAuthorization(Files);
        servers.MapGet("/{id:guid}/transfers", ListTransfersAsync).RequireAuthorization(Files);
        servers.MapGet("/{id:guid}/files/download", DownloadAsync).RequireAuthorization(Files);
        servers.MapGet("/{id:guid}/files/content", ReadContentAsync).RequireAuthorization(Files);
        servers.MapPut("/{id:guid}/files/content", SaveContentAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/files/upload", UploadAsync)
            .RequireAuthorization(Files)
            .RequireRateLimiting(ServerRateLimitPolicies.FileUpload);
        servers.MapPost("/{id:guid}/files/overwrite", OverwriteAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa)
            .RequireRateLimiting(ServerRateLimitPolicies.FileUpload);
        servers.MapPost("/{id:guid}/files/mkdir", MkdirAsync).RequireAuthorization(Files);
        servers.MapPost("/{id:guid}/files/rename", RenameAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/files/delete", DeleteAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapDelete("/{id:guid}/transfers/{transferId:guid}", DeleteTransferAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        Guid id,
        string? path,
        HttpContext context,
        ServerFileService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.ListAsync(
            id,
            path,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ReadContentAsync(
        Guid id,
        string? path,
        HttpContext context,
        ServerFileService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.ReadContentAsync(
            id,
            path,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> SaveContentAsync(
        Guid id,
        SaveServerFileRequest request,
        HttpContext context,
        ServerFileEditService edits,
        CancellationToken cancellationToken)
        => Results.Ok(await edits.SaveAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ListTransfersAsync(
        Guid id,
        int? limit,
        string? cursor,
        string? status,
        DateTimeOffset? since,
        DateTimeOffset? until,
        ServerFileService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.ListTransfersAsync(
            id,
            limit,
            cursor,
            status,
            since,
            until,
            cancellationToken));

    private static async Task<IResult> DeleteTransferAsync(
        Guid id,
        Guid transferId,
        HttpContext context,
        ServerLedgerCleanupService cleanup,
        CancellationToken cancellationToken)
    {
        await cleanup.DeleteTransferAsync(
            id,
            transferId,
            ActorContext.From(context),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task DownloadAsync(
        Guid id,
        string? path,
        HttpContext context,
        ServerFileDownloadService downloads,
        CancellationToken cancellationToken)
        => await downloads.DownloadAsync(
            id,
            path,
            context,
            ActorContext.From(context),
            cancellationToken);

    private static Task<IResult> UploadAsync(
        Guid id,
        string? path,
        HttpContext context,
        ServerFileUploadService uploads,
        IOptions<ServerRecordingOptions> options,
        CancellationToken cancellationToken)
        => UploadCoreAsync(id, path, overwrite: false, context, uploads, options, cancellationToken);

    private static Task<IResult> OverwriteAsync(
        Guid id,
        string? path,
        HttpContext context,
        ServerFileUploadService uploads,
        IOptions<ServerRecordingOptions> options,
        CancellationToken cancellationToken)
        => UploadCoreAsync(id, path, overwrite: true, context, uploads, options, cancellationToken);

    private static async Task<IResult> UploadCoreAsync(
        Guid id,
        string? path,
        bool overwrite,
        HttpContext context,
        ServerFileUploadService uploads,
        IOptions<ServerRecordingOptions> options,
        CancellationToken cancellationToken)
    {
        var limit = Math.Max(options.Value.MaxUploadBytes, 1024 * 1024);
        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();

        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = limit;
        }

        Guid? transferId = null;
        var rawTransferId = context.Request.Headers["X-Transfer-Id"].ToString().Trim();
        if (rawTransferId.Length > 0)
        {
            if (!Guid.TryParse(rawTransferId, out var parsed))
            {
                throw new Cardo.Shared.Abstractions.BusinessErrorException(
                    400,
                    "validation_failed",
                    "X-Transfer-Id 必须是 UUID。");
            }

            transferId = parsed;
        }

        if (context.Request.ContentLength is { } length && length > limit)
        {
            throw new Cardo.Shared.Abstractions.BusinessErrorException(
                413,
                "file_too_large",
                "上传文件超过服务器允许的大小。");
        }

        return Results.Json(
            await uploads.UploadAsync(
                id,
                path,
                context.Request.BodyReader,
                overwrite,
                transferId,
                baseSha256: null,
                ActorContext.From(context),
                cancellationToken),
            statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> MkdirAsync(
        Guid id,
        ServerFileOpRequest request,
        HttpContext context,
        ServerFileService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.MkdirAsync(id, request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> RenameAsync(
        Guid id,
        ServerFileOpRequest request,
        HttpContext context,
        ServerFileService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.RenameAsync(id, request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ServerFileOpRequest request,
        HttpContext context,
        ServerFileService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.DeleteAsync(id, request, ActorContext.From(context), cancellationToken));
}
