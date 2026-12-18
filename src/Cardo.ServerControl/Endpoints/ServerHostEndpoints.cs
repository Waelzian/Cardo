using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.ServerControl.Endpoints;

/// <summary>主机实时观测：进程与端口、systemd 详情、实时日志流与托管 Cron。</summary>
public static class ServerHostEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ServersRead);
    private static readonly string Operate = PermissionPolicies.For(CardoPermissions.ServersOperate);

    public static void MapServerHostEndpoints(this IEndpointRouteBuilder app)
    {
        var servers = app.MapGroup("/api/servers");

        servers.MapGet("/{id:guid}/processes", GetProcessesAsync).RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/services/{unit}/detail", GetServiceDetailAsync)
            .RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/logs/stream", StreamLogsAsync).RequireAuthorization(Read);

        servers.MapGet("/{id:guid}/cron", ListCronAsync).RequireAuthorization(Read);
        servers.MapPost("/{id:guid}/cron", SaveCronAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa)
            .RequireRateLimiting(ServerRateLimitPolicies.CommandCreate);
        servers.MapDelete("/{id:guid}/cron/{cronId}", DeleteCronAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetProcessesAsync(
        Guid id,
        int? limit,
        string? sort,
        ServerHostInspectionService inspection,
        CancellationToken cancellationToken)
        => Results.Ok(await inspection.ListProcessesAsync(id, limit, sort, cancellationToken));

    private static async Task<IResult> GetServiceDetailAsync(
        Guid id,
        string unit,
        ServerHostInspectionService inspection,
        CancellationToken cancellationToken)
        => Results.Ok(await inspection.GetServiceDetailAsync(id, unit, cancellationToken));

    private static async Task StreamLogsAsync(
        Guid id,
        string? source,
        string? target,
        int? tail,
        bool? follow,
        HttpContext context,
        ServerLogStreamService logs,
        CancellationToken cancellationToken)
    {
        if (string.Equals((source ?? string.Empty).Trim(), "file", StringComparison.OrdinalIgnoreCase))
        {
            var authorization = context.RequestServices.GetRequiredService<IAuthorizationService>();
            var result = await authorization.AuthorizeAsync(
                context.User,
                null,
                PermissionPolicies.For(CardoPermissions.ServersFiles));
            if (!result.Succeeded)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(
                    new { code = "forbidden", message = "缺少文件管理权限。" },
                    cancellationToken: cancellationToken);
                return;
            }
        }

        await logs.StreamAsync(
            id,
            source ?? string.Empty,
            target ?? string.Empty,
            tail,
            follow,
            context,
            ActorContext.From(context),
            cancellationToken);
    }

    private static async Task<IResult> ListCronAsync(
        Guid id,
        ServerCronService cron,
        CancellationToken cancellationToken)
        => Results.Ok(await cron.ListAsync(id, cancellationToken));

    private static async Task<IResult> SaveCronAsync(
        Guid id,
        SaveServerCronRequest request,
        HttpContext context,
        ServerCronService cron,
        CancellationToken cancellationToken)
        => Results.Ok(await cron.SaveAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteCronAsync(
        Guid id,
        string cronId,
        HttpContext context,
        ServerCronService cron,
        CancellationToken cancellationToken)
    {
        await cron.DeleteAsync(id, cronId, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
