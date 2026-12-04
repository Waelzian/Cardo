using Cardo.Identity.Contracts;
using Cardo.Identity.Services;
using Cardo.Identity.Settings;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Endpoints;

/// <summary>
/// cardo-auth 专用的 opaque → 内部 JWT 解析端点。只接受服务令牌 + 内网来源；
/// 响应不进入公共访问日志，也不返回给标准 introspection 客户端。
/// </summary>
public static class InternalTokenEndpoints
{
    public static void MapInternalTokenEndpoints(this IEndpointRouteBuilder app)
        => app.MapPost("/api/internal/tokens/resolve", HandleAsync);

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        IOptions<IdpOptions> options,
        AccessTokenStore accessTokens,
        IdpSettingsStore settingsStore,
        InternalTokenService internalTokens,
        ITokenMappingStore mappings,
        UserService users,
        SessionStore sessions,
        IClock clock,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";

        var unauthorized = InternalApiAuth.Authorize(context, options.Value);
        if (unauthorized is not null)
        {
            return unauthorized;
        }

        var gatewayId = context.Request.Headers["X-Cardo-Gateway-Id"].ToString();
        if (string.IsNullOrWhiteSpace(gatewayId) || gatewayId.Length > 128)
        {
            return Results.BadRequest(new
            {
                code = "gateway_id_required",
                message = "缺少有效的网关标识。",
            });
        }

        var request = await context.Request.ReadFromJsonAsync<TokenResolveRequest>(
            cancellationToken);

        var tokenHash = request?.TokenHash?.Trim().ToLowerInvariant();
        if (tokenHash is null || !IsTokenHash(tokenHash))
        {
            return Results.BadRequest(new
            {
                code = "invalid_token_hash",
                message = "token_hash 必须是 sha256 的十六进制摘要。",
            });
        }

        if (await mappings.IsTombstonedAsync(tokenHash, cancellationToken))
        {
            return Inactive();
        }

        var settings = await settingsStore.GetAsync(cancellationToken);
        var record = await accessTokens.FindActiveForGatewayAsync(
            tokenHash,
            settings.Security.Session.AdminAbsoluteLifetime,
            CardoPermissions.PlatformAdmin,
            cancellationToken);

        if (record is null)
        {
            return Inactive();
        }

        if (request!.ForceRefresh)
        {
            var refreshed = await internalTokens.RefreshAsync(
                record,
                request.Ver,
                cancellationToken);

            if (refreshed is not null)
            {
                return await RespondAsync(
                    record,
                    refreshed.Token.Token,
                    refreshed.Token.ExpiresAt.ToUnixTimeSeconds(),
                    refreshed.Ver,
                    users,
                    sessions,
                    cancellationToken);
            }
        }

        var existing = await mappings.ReadAsync(tokenHash, cancellationToken);
        var now = clock.UtcNow.ToUnixTimeSeconds();

        if (existing is not null && existing.JwtExp > now)
        {
            return await RespondAsync(
                record,
                existing.Jwt,
                existing.JwtExp,
                existing.Ver,
                users,
                sessions,
                cancellationToken);
        }

        var issued = await internalTokens.GetOrIssueMappedAsync(record, cancellationToken);
        if (issued is null)
        {
            return Inactive();
        }

        return await RespondAsync(
            record,
            issued.Token.Token,
            issued.Token.ExpiresAt.ToUnixTimeSeconds(),
            issued.Ver,
            users,
            sessions,
            cancellationToken);
    }

    private static async Task<IResult> RespondAsync(
        AccessTokenRecord record,
        string internalJwt,
        long jwtExp,
        int ver,
        UserService users,
        SessionStore sessions,
        CancellationToken cancellationToken)
    {
        long? elevatedAt = null;
        var mfaAvailable = false;

        if (record.UserId is { } userId)
        {
            var user = await users.FindByIdAsync(userId, cancellationToken);
            if (user is not null)
            {
                mfaAvailable = await users.HasTotpAsync(userId, cancellationToken)
                               || await users.HasMfaEligiblePasskeyAsync(userId, cancellationToken);
            }
        }

        if (record.Sid is { } sid)
        {
            var session = await sessions.FindActiveAsync(sid, cancellationToken);
            elevatedAt = session?.ElevatedAt?.ToUnixTimeSeconds();
        }

        return Results.Json(new TokenResolveResponse(
            true,
            internalJwt,
            jwtExp,
            record.ExpiresAt.ToUnixTimeSeconds(),
            record.UserId?.ToString() ?? record.ClientId,
            record.ClientId,
            record.ResourceIdentifier,
            record.Scope,
            record.Sid?.ToString(),
            ver,
            elevatedAt,
            mfaAvailable));
    }

    private static IResult Inactive()
        => Results.Json(new { active = false });

    private static bool IsTokenHash(string value)
    {
        if (value.Length != 64)
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (ch is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }
}
