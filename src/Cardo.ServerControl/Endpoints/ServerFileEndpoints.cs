using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Endpoints;

/// <summary>受控文件浏览、分块上传/下载与目录操作。</summary>
public static class ServerFileEndpoints
{
    private static readonly string Files = PermissionPolicies.For(CardoPermissions.ServersFiles);

    public static void MapServerFileEndpoints(this IEndpointRouteBuilder app)
    {
        var servers = app.MapGroup("/api/servers");

        servers.MapGet("/{id:guid}/files", ListAsync).RequireAuthorization(Files);
        servers.MapGet("/{id:guid}/transfers", ListTransfersAsync).RequireAuthorization(Files);
        servers.MapGet("/{id:guid}/files/download", DownloadAsync).RequireAuthorization(Files);
        servers.MapPost("/{id:guid}/files/upload", UploadAsync).RequireAuthorization(Files);
        servers.MapPost("/{id:guid}/files/overwrite", OverwriteAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/files/mkdir", MkdirAsync).RequireAuthorization(Files);
        servers.MapPost("/{id:guid}/files/rename", RenameAsync).RequireAuthorization(Files);
        servers.MapPost("/{id:guid}/files/delete", DeleteAsync)
            .RequireAuthorization(Files)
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

    private static async Task<IResult> ListTransfersAsync(
        Guid id,
        int? limit,
        ServerFileService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.ListTransfersAsync(id, limit, cancellationToken));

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

        if (context.Request.ContentLength is { } length && length > limit)
        {
            return Results.Json(
                new { code = "file_too_large", message = "上传文件超过服务器允许的大小。" },
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        return Results.Ok(await uploads.UploadAsync(
            id,
            path,
            context.Request.BodyReader,
            overwrite,
            ActorContext.From(context),
            cancellationToken));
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
