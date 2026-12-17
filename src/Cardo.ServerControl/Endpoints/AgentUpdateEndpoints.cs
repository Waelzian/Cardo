using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>Agent 发行包与灰度更新任务；下载端点用短期令牌供代理匿名拉取。</summary>
public static class AgentUpdateEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ServersRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.ServersWrite);

    public static void MapAgentUpdateEndpoints(this IEndpointRouteBuilder app)
    {
        var releases = app.MapGroup("/api/servers/agent-releases");
        releases.MapGet(string.Empty, ListReleasesAsync).RequireAuthorization(Read);
        releases.MapPost(string.Empty, UploadReleaseAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        releases.MapDelete("/{id:guid}", DeleteReleaseAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        var jobs = app.MapGroup("/api/servers/agent-update-jobs");
        jobs.MapGet(string.Empty, ListJobsAsync).RequireAuthorization(Read);
        jobs.MapGet("/{id:guid}", GetJobAsync).RequireAuthorization(Read);
        jobs.MapPost(string.Empty, CreateJobAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        jobs.MapPost("/{id:guid}/resume", ResumeJobAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapGet("/server-agent/updates/{id:guid}", DownloadAsync).AllowAnonymous();
    }

    private static async Task<IResult> ListReleasesAsync(
        AgentReleaseService releases,
        CancellationToken cancellationToken)
        => Results.Ok(await releases.ListAsync(cancellationToken));

    private static async Task<IResult> UploadReleaseAsync(
        HttpRequest request,
        HttpContext context,
        AgentReleaseService releases,
        CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
        {
            throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                "invalid_request",
                "请使用 multipart/form-data 上传发行包。");
        }

        var feature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = 220L * 1024 * 1024;
        }

        var form = await request.ReadFormAsync(cancellationToken);
        var file = form.Files.FirstOrDefault()
                   ?? throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                       "invalid_file",
                       "缺少发行包文件。");

        return Results.Ok(await releases.UploadAsync(
            form["version"].ToString(),
            form["platform"].ToString(),
            form["arch"].ToString(),
            file,
            ActorContext.From(context),
            cancellationToken));
    }

    private static async Task<IResult> DeleteReleaseAsync(
        Guid id,
        HttpContext context,
        AgentReleaseService releases,
        CancellationToken cancellationToken)
    {
        await releases.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListJobsAsync(
        int? limit,
        string? cursor,
        AgentUpdateService updates,
        CancellationToken cancellationToken)
        => Results.Ok(await updates.ListAsync(limit, cursor, cancellationToken));

    private static async Task<IResult> GetJobAsync(
        Guid id,
        AgentUpdateService updates,
        CancellationToken cancellationToken)
        => Results.Ok(await updates.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateJobAsync(
        AgentUpdateJobRequest request,
        HttpContext context,
        AgentUpdateService updates,
        CancellationToken cancellationToken)
        => Results.Ok(await updates.CreateAsync(request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> ResumeJobAsync(
        Guid id,
        HttpContext context,
        AgentUpdateService updates,
        CancellationToken cancellationToken)
        => Results.Ok(await updates.ResumeAsync(id, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> DownloadAsync(
        Guid id,
        HttpContext context,
        AgentReleaseService releases,
        AgentUpdateTokenService tokens,
        CancellationToken cancellationToken)
    {
        // 令牌只从请求头读取，下载地址里不携带任何凭证。
        var authorization = context.Request.Headers.Authorization.ToString();
        var presented = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization[7..].Trim()
            : string.Empty;

        if (!tokens.Validate(presented, id))
        {
            return Results.NotFound();
        }

        var release = await releases.GetAsync(id, cancellationToken);
        var file = releases.ResolveFile(release);
        if (file is null)
        {
            return Results.NotFound();
        }

        // 下载凭证有时效，禁止任何中间缓存留存。
        context.Response.Headers.CacheControl = "no-store";

        return Results.File(file.Value.Path, "application/octet-stream", release.FileName);
    }
}
