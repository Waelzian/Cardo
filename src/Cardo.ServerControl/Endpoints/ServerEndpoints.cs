using System.Text.Json;
using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>服务器管理面端点；所有写操作写 <c>platform.audit_events</c>。</summary>
public static class ServerEndpoints
{
    private static readonly JsonSerializerOptions SseJsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ServersRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.ServersWrite);

    public static void MapServerEndpoints(this IEndpointRouteBuilder app)
    {
        var servers = app.MapGroup("/api/servers");

        servers.MapGet("", ListAsync).RequireAuthorization(Read);
        servers.MapGet("/defaults", () => Results.Ok(ServerDefaults.Create()))
            .RequireAuthorization(Read);
        servers.MapGet("/summary", SummaryAsync).RequireAuthorization(Read);
        servers.MapPost("", CreateAsync).RequireAuthorization(Write);
        servers.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        servers.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Write);
        servers.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/enrollment-tokens", CreateTokenAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/agent/revoke", RevokeAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapGet("/{id:guid}/telemetry", TelemetryAsync).RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/telemetry/interfaces", TelemetryInterfacesAsync).RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/telemetry/live", TelemetryLiveAsync).RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/telemetry/live/stream", TelemetryLiveStreamAsync).RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/agent/certificate", CertificateAsync).RequireAuthorization(Read);
    }

    private static async Task<IResult> ListAsync(
        int? limit,
        string? cursor,
        string? status,
        string? tag,
        string? q,
        ServerManagementService servers,
        CancellationToken cancellationToken)
        => Results.Ok(await servers.ListAsync(
            new ServerListQuery(limit, cursor, status, tag, q),
            cancellationToken));

    private static async Task<IResult> SummaryAsync(
        ServerManagementService servers,
        CancellationToken cancellationToken)
        => Results.Ok(await servers.GetSummaryAsync(cancellationToken));

    private static async Task<IResult> CreateAsync(
        CreateServerRequest request,
        HttpContext context,
        ServerManagementService servers,
        CancellationToken cancellationToken)
        => Results.Ok(await servers.CreateAsync(
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        ServerManagementService servers,
        CancellationToken cancellationToken)
        => Results.Ok(await servers.GetAsync(id, cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateServerRequest request,
        HttpContext context,
        ServerManagementService servers,
        CancellationToken cancellationToken)
        => Results.Ok(await servers.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        ServerManagementService servers,
        CancellationToken cancellationToken)
    {
        await servers.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> CreateTokenAsync(
        Guid id,
        HttpContext context,
        ServerEnrollmentService enrollment,
        CancellationToken cancellationToken)
        => Results.Ok(await enrollment.CreateTokenAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RevokeAsync(
        Guid id,
        HttpContext context,
        ServerEnrollmentService enrollment,
        CancellationToken cancellationToken)
    {
        await enrollment.RevokeAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> TelemetryAsync(
        Guid id,
        string? window,
        ServerTelemetryService telemetry,
        CancellationToken cancellationToken)
        => Results.Ok(await telemetry.GetAsync(id, window, cancellationToken));

    private static async Task<IResult> TelemetryInterfacesAsync(
        Guid id,
        string? window,
        ServerTelemetryService telemetry,
        CancellationToken cancellationToken)
        => Results.Ok(await telemetry.GetInterfacesAsync(id, window, cancellationToken));

    private static IResult TelemetryLiveAsync(
        Guid id,
        ServerTelemetryService telemetry,
        ServerTelemetryWatchService watch)
    {
        watch.Touch(id);
        return Results.Ok(telemetry.GetLive(id));
    }

    private static async Task TelemetryLiveStreamAsync(
        Guid id,
        HttpContext context,
        ServerTelemetryService telemetry,
        ServerTelemetryWatchService watch,
        CancellationToken cancellationToken)
    {
        watch.Touch(id);
        var (initial, subscription, lastRow) = telemetry.SubscribeLive(id);
        using (subscription)
        {
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";
            context.Response.Headers["X-Accel-Buffering"] = "no";
            await context.Response.WriteAsync(
                $"event: snapshot\ndata: {JsonSerializer.Serialize(initial, SseJsonOptions)}\n\n",
                cancellationToken);
            await context.Response.Body.FlushAsync(cancellationToken);

            var prev = lastRow;
            var lastKeepAlive = DateTimeOffset.UtcNow;
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    using var tickCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    tickCts.CancelAfter(TimeSpan.FromSeconds(15));
                    try
                    {
                        var row = await subscription.Reader.ReadAsync(tickCts.Token);
                        watch.Touch(id);
                        telemetry.TouchLiveViewer(id);
                        var sample = ServerTelemetryService.ToLiveSample(row, prev);
                        prev = row;
                        await context.Response.WriteAsync(
                            $"event: sample\ndata: {JsonSerializer.Serialize(sample, SseJsonOptions)}\n\n",
                            cancellationToken);
                        await context.Response.Body.FlushAsync(cancellationToken);
                        lastKeepAlive = DateTimeOffset.UtcNow;
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        if (DateTimeOffset.UtcNow - lastKeepAlive >= TimeSpan.FromSeconds(14))
                        {
                            watch.Touch(id);
                            telemetry.TouchLiveViewer(id);
                            await context.Response.WriteAsync(": ping\n\n", cancellationToken);
                            await context.Response.Body.FlushAsync(cancellationToken);
                            lastKeepAlive = DateTimeOffset.UtcNow;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 客户端断开连接。
            }
            catch (IOException)
            {
                // 客户端写入途中断开。
            }
        }
    }

    private static async Task<IResult> CertificateAsync(
        Guid id,
        HttpContext context,
        ServerManagementService servers,
        CancellationToken cancellationToken)
        => Results.Ok(await servers.GetCertificateAsync(
            id,
            ActorContext.From(context),
            cancellationToken));
}
