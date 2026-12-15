using Cardo.Apps.Infrastructure;
using Cardo.Apps.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Apps.Endpoints;

/// <summary>原生程序制品上传与受控下载；下载端点用短期令牌供 agent 匿名拉取。</summary>
public static class AppArtifactEndpoints
{
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.AppsWrite);

    public static void MapAppArtifactEndpoints(this IEndpointRouteBuilder app)
    {
        var artifacts = app.MapGroup("/api/apps/artifacts");
        artifacts.MapPost(string.Empty, UploadAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapGet("/api/apps/artifacts/{id:guid}", DownloadAsync).AllowAnonymous();
    }

    private static async Task<IResult> UploadAsync(
        HttpRequest request,
        HttpContext context,
        AppArtifactService artifacts,
        Microsoft.Extensions.Options.IOptions<AppStoreOptions> options,
        CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
        {
            throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                "invalid_request",
                "请使用 multipart/form-data 上传制品。");
        }

        var feature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = options.Value.MaxArtifactBytes + (1024 * 1024);
        }

        var form = await request.ReadFormAsync(cancellationToken);
        var file = form.Files.FirstOrDefault()
                   ?? throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                       "invalid_file",
                       "缺少制品文件。");

        return Results.Ok(await artifacts.UploadAsync(file, cancellationToken));
    }

    private static IResult DownloadAsync(
        Guid id,
        string? token,
        AppArtifactService artifacts)
    {
        var file = artifacts.Resolve(id, token);
        if (file is null)
        {
            return Results.NotFound();
        }

        return Results.File(file.Value.Path, "application/octet-stream", file.Value.FileName);
    }
}
