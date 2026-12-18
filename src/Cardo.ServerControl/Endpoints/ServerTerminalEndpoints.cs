using System.Security.Claims;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Http;
using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Endpoints;

/// <summary>Web 终端：ticket 签发、WebSocket 桥接、会话列表与录制回放。</summary>
public static class ServerTerminalEndpoints
{
    private const string TicketProtocolPrefix = "cardo-ticket.";
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.ServersWrite);
    private static readonly string Terminal = PermissionPolicies.For(CardoPermissions.ServersTerminal);

    public static void MapServerTerminalEndpoints(this IEndpointRouteBuilder app)
    {
        var servers = app.MapGroup("/api/servers");

        servers.MapPost("/{id:guid}/terminal-sessions", CreateAsync)
            .RequireAuthorization(Terminal)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa)
            .RequireRateLimiting(ServerRateLimitPolicies.TerminalTicket);

        servers.MapGet("/{id:guid}/terminal-sessions", ListAsync).RequireAuthorization(Terminal);

        servers.MapGet("/{id:guid}/terminal-sessions/{sid:guid}/recording", GetRecordingAsync)
            .RequireAuthorization(Terminal);

        servers.MapGet("/{id:guid}/terminal-sessions/{sid:guid}/ws", WebSocketAsync)
            .RequireAuthorization(Terminal);

        servers.MapDelete("/{id:guid}/terminal-sessions/{sid:guid}", DeleteSessionAsync)
            .RequireAuthorization(Terminal)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> CreateAsync(
        Guid id,
        CreateTerminalSessionRequest request,
        HttpContext context,
        TerminalSessionService terminals,
        CancellationToken cancellationToken)
        => Results.Ok(await terminals.CreateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ListAsync(
        Guid id,
        int? limit,
        string? cursor,
        TerminalSessionService terminals,
        CancellationToken cancellationToken)
        => Results.Ok(await terminals.ListAsync(id, limit, cursor, cancellationToken));

    private static async Task<IResult> DeleteSessionAsync(
        Guid id,
        Guid sid,
        HttpContext context,
        ServerLedgerCleanupService cleanup,
        CancellationToken cancellationToken)
    {
        await cleanup.DeleteTerminalSessionAsync(
            id,
            sid,
            ActorContext.From(context),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetRecordingAsync(
        Guid id,
        Guid sid,
        HttpContext context,
        TerminalSessionService terminals,
        CancellationToken cancellationToken)
    {
        var (_, file) = await terminals.GetRecordingAsync(
            id,
            sid,
            ActorContext.From(context),
            cancellationToken);

        return Results.File(
            file.FullName,
            "application/x-asciicast",
            $"{sid:N}.cast",
            enableRangeProcessing: true,
            lastModified: file.LastWriteTimeUtc);
    }

    private static async Task WebSocketAsync(
        Guid id,
        Guid sid,
        HttpContext context,
        TerminalTicketStore tickets,
        CardoDbContext db,
        TerminalSocketBridge bridge,
        ServerConcurrencyLimiter limiter,
        ServerAgentSessionHub hub,
        ApiErrorWriter errorWriter,
        IOptions<ServerRecordingOptions> options)
    {
        if (!IsOriginAllowed(context, options.Value))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var session = await db.ServerTerminalSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == sid && x.ServerId == id,
                context.RequestAborted);

        if (session is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (session.Status != ServerTerminalStatuses.Open)
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            return;
        }

        // 浏览器 WebSocket 不能自定义 header，ticket 只走子协议，避免留在 URL/访问日志。
        var protocol = context.WebSockets.WebSocketRequestedProtocols
            .FirstOrDefault(item => item.StartsWith(TicketProtocolPrefix, StringComparison.Ordinal));

        if (protocol is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var rawTicket = protocol[TicketProtocolPrefix.Length..];
        var peeked = tickets.Peek(rawTicket);
        if (peeked is null || peeked.ServerId != id || peeked.SessionId != sid)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (peeked.UserId is not null
            && (!Guid.TryParse(userId, out var current) || current != peeked.UserId))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var server = await db.Servers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, context.RequestAborted);

        if (server is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (server.Status != ServerStatuses.Active)
        {
            await errorWriter.WriteAsync(
                context,
                409,
                "server_disabled",
                "服务器已停用，禁止打开终端。",
                cancellationToken: CancellationToken.None);
            return;
        }

        if (!server.TerminalEnabled)
        {
            await errorWriter.WriteAsync(
                context,
                403,
                "terminal_disabled",
                "服务器未开启终端能力。",
                cancellationToken: CancellationToken.None);
            return;
        }

        if (server.ReadOnly)
        {
            await errorWriter.WriteAsync(
                context,
                409,
                "server_read_only",
                "服务器处于只读模式，禁止打开终端。",
                cancellationToken: CancellationToken.None);
            return;
        }

        if (!hub.IsOnline(id))
        {
            await errorWriter.WriteAsync(
                context,
                409,
                "agent_offline",
                "服务器代理不在线。",
                cancellationToken: CancellationToken.None);
            return;
        }

        // 先占并发配额再消费 ticket：配额不足（429）不会烧掉一次性 ticket。
        IDisposable lease;
        try
        {
            lease = await limiter.AcquireTerminalAsync(id, context.RequestAborted);
        }
        catch (BusinessErrorException ex)
        {
            await errorWriter.WriteAsync(
                context,
                ex.StatusCode,
                ex.Code,
                ex.Message,
                cancellationToken: CancellationToken.None);
            return;
        }

        using var leaseScope = lease;
        var value = tickets.Consume(rawTicket);
        if (value is null || value.ServerId != id || value.SessionId != sid)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (value.UserId is not null
            && (!Guid.TryParse(userId, out var confirmed) || confirmed != value.UserId))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await bridge.RunAsync(context, session, protocol, context.RequestAborted, lease);
    }

    private static bool IsOriginAllowed(HttpContext context, ServerRecordingOptions options)
    {
        var origin = context.Request.Headers.Origin.ToString().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(origin))
        {
            return false;
        }

        var expected = $"{context.Request.Scheme}://{context.Request.Host}";
        if (string.Equals(origin, expected, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return options.WebSocketAllowedOrigins
            .Any(item => !string.IsNullOrWhiteSpace(item)
                         && string.Equals(origin, item.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
    }
}
