using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>文件批量操作、权限修改与压缩解压。</summary>
public static class ServerFileBatchEndpoints
{
    private static readonly string Files = PermissionPolicies.For(CardoPermissions.ServersFiles);

    public static void MapServerFileBatchEndpoints(this IEndpointRouteBuilder app)
    {
        var servers = app.MapGroup("/api/servers");

        servers.MapPost("/{id:guid}/files/batch/delete", BatchDeleteAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/files/batch/move", BatchMoveAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/files/chmod", ChmodAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/files/compress", CompressAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/files/extract", ExtractAsync)
            .RequireAuthorization(Files)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> BatchDeleteAsync(
        Guid id,
        ServerFileBatchRequest request,
        HttpContext context,
        ServerFileExtendedService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.BatchDeleteAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> BatchMoveAsync(
        Guid id,
        ServerFileMoveRequest request,
        HttpContext context,
        ServerFileExtendedService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.BatchMoveAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ChmodAsync(
        Guid id,
        ServerFileChmodRequest request,
        HttpContext context,
        ServerFileExtendedService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.ChmodAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> CompressAsync(
        Guid id,
        ServerFileCompressRequest request,
        HttpContext context,
        ServerFileExtendedService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.CompressAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ExtractAsync(
        Guid id,
        ServerFileExtractRequest request,
        HttpContext context,
        ServerFileExtendedService files,
        CancellationToken cancellationToken)
        => Results.Ok(await files.ExtractAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));
}
