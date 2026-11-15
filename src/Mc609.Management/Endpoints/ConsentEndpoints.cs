using System.Security.Claims;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Management.Endpoints;

/// <summary>同意页的后端。请求必须是 pending、浏览器 nonce 匹配、用户一致。</summary>
public static class ConsentEndpoints
{
    public static void MapConsentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/oidc/authorization-requests")
            .RequireAuthorization()
            .RequireRateLimiting(OidcRateLimitPolicies.Consent);

        group.MapGet("/{requestId:guid}", GetAsync);
        group.MapPost("/{requestId:guid}/decision", DecideAsync);
    }

    private static async Task<IResult> GetAsync(
        Guid requestId,
        HttpContext httpContext,
        ClaimsPrincipal principal,
        AuthorizationRequestStore requests,
        ClientStore clients,
        ConsentService consents,
        Mc609DbContext db,
        CancellationToken cancellationToken)
    {
        var (request, error) = await LoadPendingAsync(
            requestId,
            httpContext,
            principal,
            requests,
            cancellationToken);

        if (error is not null)
        {
            return error;
        }

        var client = await clients.FindByClientIdAsync(request!.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return Results.Json(new ApiError("unauthorized_client", "客户端不可用。"), statusCode: 400);
        }

        var session = AuthorizeSessionReader.Read(principal)!;
        var bound = await requests.BindUserAsync(
            requestId,
            session.UserId,
            session.Sid,
            session.AuthTime,
            session.Amr,
            cancellationToken);

        if (!bound)
        {
            return Results.Json(new ApiError("user_mismatch", "当前登录用户与授权请求不一致。"), statusCode: 403);
        }

        var detail = await BuildDetailsAsync(request, client, session.UserId, consents, db, cancellationToken);
        httpContext.Response.Headers.CacheControl = "no-store";
        return Results.Ok(detail);
    }

    private static async Task<IResult> DecideAsync(
        Guid requestId,
        ConsentDecisionRequest decision,
        HttpContext httpContext,
        ClaimsPrincipal principal,
        AuthorizationRequestStore requests,
        ClientStore clients,
        ConsentService consents,
        Mc609DbContext db,
        OidcIssuerAccessor issuerAccessor,
        CancellationToken cancellationToken)
    {
        var (request, error) = await LoadPendingAsync(
            requestId,
            httpContext,
            principal,
            requests,
            cancellationToken);

        if (error is not null)
        {
            return error;
        }

        var client = await clients.FindByClientIdAsync(request!.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return Results.Json(new ApiError("unauthorized_client", "客户端不可用。"), statusCode: 400);
        }

        var session = AuthorizeSessionReader.Read(principal)!;
        var bound = await requests.BindUserAsync(
            requestId,
            session.UserId,
            session.Sid,
            session.AuthTime,
            session.Amr,
            cancellationToken);

        if (!bound)
        {
            return Results.Json(new ApiError("user_mismatch", "当前登录用户与授权请求不一致。"), statusCode: 403);
        }

        httpContext.Response.Headers.CacheControl = "no-store";

        if (!decision.Approve)
        {
            var denied = await requests.MarkDeniedAsync(requestId, cancellationToken);
            if (!denied)
            {
                return Results.Json(new ApiError("already_decided", "授权请求已处理。"), statusCode: 409);
            }

            AuthorizationRequestCookie.Clear(httpContext);
            var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
            return Results.Ok(new ConsentDecisionResponse(AuthorizeUrlBuilder.BuildError(
                request.RedirectUri,
                request.State,
                "access_denied",
                "用户拒绝了授权请求。",
                issuer)));
        }

        var requested = TokenIssuer.SplitScopes(request.RequestedScope);
        var offlineRequested = requested.Contains(Mc609Scopes.OfflineAccess);
        var offlineGranted = offlineRequested && decision.AllowOfflineAccess;

        var grantedScopes = requested
            .Where(scope => scope != Mc609Scopes.OfflineAccess || offlineGranted)
            .ToList();

        var scopeRows = await db.OidcScopes
            .AsNoTracking()
            .Where(x => grantedScopes.Contains(x.Name))
            .ToListAsync(cancellationToken);

        var resourceIds = scopeRows.ToDictionary(x => x.Name, x => x.ResourceId, StringComparer.Ordinal);

        var grantMap = new Dictionary<string, Guid?>(StringComparer.Ordinal);
        if (client.ConsentMode != OidcConsentModes.Preauthorized)
        {
            foreach (var scope in grantedScopes.Where(x => x != Mc609Scopes.OfflineAccess))
            {
                grantMap[scope] = resourceIds.TryGetValue(scope, out var resourceId) ? resourceId : null;
            }
        }

        if (offlineGranted)
        {
            grantMap[Mc609Scopes.OfflineAccess] = null;
        }

        await consents.GrantAsync(session.UserId, client.Id, grantMap, cancellationToken);

        if (offlineRequested && !offlineGranted)
        {
            await consents.RevokeOfflineAccessAsync(
                session.UserId,
                client.Id,
                client.ClientId,
                cancellationToken);
        }

        var approved = await requests.MarkApprovedAsync(
            requestId,
            TokenIssuer.JoinScopes(grantedScopes),
            offlineGranted,
            session.UserId,
            session.Sid,
            session.AuthTime,
            session.Amr,
            cancellationToken);

        if (!approved)
        {
            return Results.Json(new ApiError("already_decided", "授权请求已处理。"), statusCode: 409);
        }

        return Results.Ok(new ConsentDecisionResponse($"/connect/authorize?request_id={requestId:D}"));
    }

    private static async Task<(AuthorizationRequestRecord? Request, IResult? Error)> LoadPendingAsync(
        Guid requestId,
        HttpContext httpContext,
        ClaimsPrincipal principal,
        AuthorizationRequestStore requests,
        CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(requestId, cancellationToken);
        if (request is null)
        {
            return (null, Results.NotFound());
        }

        if (!AuthorizationRequestCookie.Matches(
                AuthorizationRequestCookie.Read(httpContext),
                request.BrowserNonce))
        {
            return (null, Results.Json(
                new ApiError("invalid_request", "浏览器校验失败，请重新发起登录。"),
                statusCode: 400));
        }

        if (request.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return (null, Results.Json(new ApiError("expired", "授权请求已过期。"), statusCode: 410));
        }

        if (request.Status != AuthorizationRequestStatuses.Pending)
        {
            return (null, Results.Json(new ApiError("already_decided", "授权请求已处理。"), statusCode: 409));
        }

        var session = AuthorizeSessionReader.Read(principal);
        if (session is null)
        {
            return (null, Results.Unauthorized());
        }

        if (request.UserId is not null && request.UserId != session.UserId)
        {
            return (null, Results.Json(
                new ApiError("user_mismatch", "当前登录用户与授权请求不一致。"),
                statusCode: 403));
        }

        return (request, null);
    }

    private static async Task<AuthorizationRequestDetailsResponse> BuildDetailsAsync(
        AuthorizationRequestRecord request,
        OidcClient client,
        Guid userId,
        ConsentService consents,
        Mc609DbContext db,
        CancellationToken cancellationToken)
    {
        var requested = TokenIssuer.SplitScopes(request.RequestedScope);
        var granted = await consents.GetGrantedScopesAsync(userId, client.Id, cancellationToken);
        var rows = await db.OidcScopes
            .AsNoTracking()
            .Where(x => requested.Contains(x.Name))
            .ToListAsync(cancellationToken);

        var rowMap = rows.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var scopes = requested
            .Select(name =>
            {
                rowMap.TryGetValue(name, out var row);
                var isOffline = name == Mc609Scopes.OfflineAccess;
                var alreadyGranted = isOffline
                    ? granted.Contains(name)
                    : client.ConsentMode == OidcConsentModes.Preauthorized || granted.Contains(name);

                return new ConsentScopeResponse(
                    name,
                    row?.DisplayName ?? name,
                    row?.Description,
                    isOffline,
                    alreadyGranted);
            })
            .ToList();

        string? resourceDisplayName = null;
        if (!string.IsNullOrWhiteSpace(request.ResourceIdentifier))
        {
            resourceDisplayName = await db.OidcResources
                .AsNoTracking()
                .Where(x => x.Identifier == request.ResourceIdentifier)
                .Select(x => x.DisplayName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new AuthorizationRequestDetailsResponse(
            request.RequestId,
            client.ClientId,
            client.DisplayName,
            client.Description,
            request.ResourceIdentifier,
            resourceDisplayName,
            client.ConsentMode == OidcConsentModes.Preauthorized,
            requested.Contains(Mc609Scopes.OfflineAccess),
            granted.Contains(Mc609Scopes.OfflineAccess),
            scopes);
    }
}
