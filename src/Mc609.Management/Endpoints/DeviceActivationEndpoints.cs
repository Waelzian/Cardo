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

/// <summary>设备激活页后端。用户必须明确批准或拒绝，预授权也不能跳过这一步。</summary>
public static class DeviceActivationEndpoints
{
    public static void MapDeviceActivationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/oidc/device")
            .RequireAuthorization()
            .RequireRateLimiting(OidcRateLimitPolicies.DeviceActivation);

        group.MapGet("", GetAsync);
        group.MapPost("/decision", DecideAsync);
    }

    private static async Task<IResult> GetAsync(
        string? user_code,
        HttpContext httpContext,
        ClaimsPrincipal principal,
        DeviceCodeStore deviceCodes,
        ClientStore clients,
        ConsentService consents,
        Mc609DbContext db,
        CancellationToken cancellationToken)
    {
        var normalized = OidcTokenGenerator.NormalizeUserCode(user_code ?? string.Empty);
        if (normalized.Length != 8)
        {
            return NotFound();
        }

        var record = await deviceCodes.FindByUserCodeAsync(normalized, cancellationToken);
        if (record is null || record.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return NotFound();
        }

        if (record.Status != DeviceCodeStatuses.Pending)
        {
            return Results.Json(new ApiError("already_decided", "设备码已处理。"), statusCode: 409);
        }

        var client = await clients.FindByClientIdAsync(record.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return Results.Json(new ApiError("unauthorized_client", "客户端不可用。"), statusCode: 400);
        }

        var session = AuthorizeSessionReader.Read(principal);
        if (session is null)
        {
            return Results.Unauthorized();
        }

        var detail = await BuildDetailsAsync(record, client, session.UserId, consents, db, cancellationToken);
        httpContext.Response.Headers.CacheControl = "no-store";
        return Results.Ok(detail);
    }

    private static async Task<IResult> DecideAsync(
        DeviceActivationDecisionRequest request,
        HttpContext httpContext,
        ClaimsPrincipal principal,
        DeviceCodeStore deviceCodes,
        ClientStore clients,
        ConsentService consents,
        Mc609DbContext db,
        CancellationToken cancellationToken)
    {
        var normalized = OidcTokenGenerator.NormalizeUserCode(request.UserCode);
        if (normalized.Length != 8)
        {
            return NotFound();
        }

        var record = await deviceCodes.FindByUserCodeAsync(normalized, cancellationToken);
        if (record is null || record.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return NotFound();
        }

        if (record.Status != DeviceCodeStatuses.Pending)
        {
            return Results.Json(new ApiError("already_decided", "设备码已处理。"), statusCode: 409);
        }

        var client = await clients.FindByClientIdAsync(record.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return Results.Json(new ApiError("unauthorized_client", "客户端不可用。"), statusCode: 400);
        }

        var session = AuthorizeSessionReader.Read(principal);
        if (session is null)
        {
            return Results.Unauthorized();
        }

        httpContext.Response.Headers.CacheControl = "no-store";

        if (!request.Approve)
        {
            var denied = await deviceCodes.DenyAsync(record.Id, cancellationToken);
            return denied
                ? Results.Ok(new DeviceActivationDecisionResponse("denied"))
                : Results.Json(new ApiError("already_decided", "设备码已处理。"), statusCode: 409);
        }

        var requested = TokenIssuer.SplitScopes(record.Scope);
        var offlineRequested = requested.Contains(Mc609Scopes.OfflineAccess);
        var offlineGranted = offlineRequested && request.AllowOfflineAccess;

        var grantedScopes = requested
            .Where(scope => scope != Mc609Scopes.OfflineAccess || offlineGranted)
            .ToList();

        await consents.GrantAsync(
            session.UserId,
            client.Id,
            grantedScopes,
            client.ConsentMode == OidcConsentModes.Preauthorized
                ? OidcConsentSources.Preauthorized
                : OidcConsentSources.User,
            record.ResourceIdentifier,
            cancellationToken);

        if (offlineRequested && !offlineGranted)
        {
            await consents.RevokeOfflineAccessAsync(
                session.UserId,
                client.Id,
                client.ClientId,
                record.ResourceIdentifier,
                cancellationToken);
        }

        var approved = await deviceCodes.ApproveAsync(
            record.Id,
            session.UserId,
            session.Sid,
            session.AuthTime,
            session.Amr,
            TokenIssuer.JoinScopes(grantedScopes),
            offlineGranted,
            cancellationToken);

        return approved
            ? Results.Ok(new DeviceActivationDecisionResponse("approved"))
            : Results.Json(new ApiError("already_decided", "设备码已处理。"), statusCode: 409);
    }

    private static async Task<DeviceActivationDetailsResponse> BuildDetailsAsync(
        DeviceCodeRecord record,
        OidcClient client,
        Guid userId,
        ConsentService consents,
        Mc609DbContext db,
        CancellationToken cancellationToken)
    {
        var requested = TokenIssuer.SplitScopes(record.Scope);
        var granted = await consents.GetGrantedScopesAsync(userId, client.Id, cancellationToken);
        var offlineGranted = requested.Contains(Mc609Scopes.OfflineAccess)
                             && await consents.HasOfflineAccessAsync(
                                 userId,
                                 client.Id,
                                 record.ResourceIdentifier,
                                 cancellationToken);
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
                    ? offlineGranted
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
        if (!string.IsNullOrWhiteSpace(record.ResourceIdentifier))
        {
            resourceDisplayName = await db.OidcResources
                .AsNoTracking()
                .Where(x => x.Identifier == record.ResourceIdentifier)
                .Select(x => x.DisplayName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new DeviceActivationDetailsResponse(
            $"{record.UserCode[..4]}-{record.UserCode[4..]}",
            client.ClientId,
            client.DisplayName,
            client.Description,
            record.ResourceIdentifier,
            resourceDisplayName,
            client.ConsentMode == OidcConsentModes.Preauthorized,
            requested.Contains(Mc609Scopes.OfflineAccess),
            offlineGranted,
            scopes);
    }

    private static IResult NotFound()
        => Results.Json(new ApiError("invalid_user_code", "设备码无效或已过期。"), statusCode: 404);
}
