using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

public enum ConsentInteractionStatus
{
    Ok,
    NotFound,
    BrowserMismatch,
    Expired,
    AlreadyDecided,
    UserMismatch,
    ClientUnavailable,
}

public sealed record ConsentDetailsResult(
    ConsentInteractionStatus Status,
    AuthorizationRequestDetailsResponse? Details);

public sealed record ConsentDecisionResult(ConsentInteractionStatus Status, string? RedirectUrl);

/// <summary>同意页的后端流程：校验请求状态与用户，再写入同意并推进授权请求。</summary>
public sealed class ConsentInteractionService(
    AuthorizationRequestStore requests,
    ClientStore clients,
    ConsentService consents,
    OidcIssuerAccessor issuerAccessor,
    CardoDbContext db)
{
    public async Task<ConsentDetailsResult> GetAsync(
        Guid requestId,
        bool browserMatches,
        AuthorizeSession session,
        CancellationToken cancellationToken)
    {
        var (request, status) = await LoadPendingAsync(
            requestId,
            browserMatches,
            session,
            cancellationToken);

        if (request is null)
        {
            return new ConsentDetailsResult(status, null);
        }

        var client = await clients.FindByClientIdAsync(request.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return new ConsentDetailsResult(ConsentInteractionStatus.ClientUnavailable, null);
        }

        var bound = await requests.BindUserAsync(
            requestId,
            session.UserId,
            session.AuthTime,
            session.Amr,
            cancellationToken);

        if (!bound)
        {
            return new ConsentDetailsResult(ConsentInteractionStatus.UserMismatch, null);
        }

        return new ConsentDetailsResult(
            ConsentInteractionStatus.Ok,
            await BuildDetailsAsync(request, client, session.UserId, cancellationToken));
    }

    public async Task<ConsentDecisionResult> DecideAsync(
        Guid requestId,
        bool browserMatches,
        AuthorizeSession session,
        ConsentDecisionRequest decision,
        CancellationToken cancellationToken)
    {
        var (request, status) = await LoadPendingAsync(
            requestId,
            browserMatches,
            session,
            cancellationToken);

        if (request is null)
        {
            return new ConsentDecisionResult(status, null);
        }

        var client = await clients.FindByClientIdAsync(request.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return new ConsentDecisionResult(ConsentInteractionStatus.ClientUnavailable, null);
        }

        var bound = await requests.BindUserAsync(
            requestId,
            session.UserId,
            session.AuthTime,
            session.Amr,
            cancellationToken);

        if (!bound)
        {
            return new ConsentDecisionResult(ConsentInteractionStatus.UserMismatch, null);
        }

        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);

        if (!decision.Approve)
        {
            var denied = await requests.MarkDeniedAsync(requestId, cancellationToken);
            return denied
                ? new ConsentDecisionResult(
                    ConsentInteractionStatus.Ok,
                    AuthorizeUrlBuilder.BuildError(
                        request.RedirectUri,
                        request.State,
                        "access_denied",
                        "用户拒绝了授权请求。",
                        issuer))
                : new ConsentDecisionResult(ConsentInteractionStatus.AlreadyDecided, null);
        }

        var requested = TokenIssuer.SplitScopes(request.RequestedScope);
        var offlineRequested = requested.Contains(CardoScopes.OfflineAccess);
        var offlineGranted = offlineRequested && decision.AllowOfflineAccess;

        var grantedScopes = requested
            .Where(scope => scope != CardoScopes.OfflineAccess || offlineGranted)
            .ToList();

        await consents.GrantAsync(
            session.UserId,
            client.Id,
            grantedScopes,
            client.ConsentMode == OidcConsentModes.Preauthorized
                ? OidcConsentSources.Preauthorized
                : OidcConsentSources.User,
            request.ResourceIdentifier,
            cancellationToken);

        if (offlineRequested && !offlineGranted)
        {
            await consents.RevokeOfflineAccessAsync(
                session.UserId,
                client.Id,
                client.ClientId,
                request.ResourceIdentifier,
                cancellationToken);
        }

        var approved = await requests.MarkApprovedAsync(
            requestId,
            TokenIssuer.JoinScopes(grantedScopes),
            offlineGranted,
            session.UserId,
            session.AuthTime,
            session.Amr,
            cancellationToken);

        return approved
            ? new ConsentDecisionResult(
                ConsentInteractionStatus.Ok,
                $"/connect/authorize?request_id={requestId:D}")
            : new ConsentDecisionResult(ConsentInteractionStatus.AlreadyDecided, null);
    }

    private async Task<(AuthorizationRequestRecord? Request, ConsentInteractionStatus Status)> LoadPendingAsync(
        Guid requestId,
        bool browserMatches,
        AuthorizeSession session,
        CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(requestId, cancellationToken);
        if (request is null)
        {
            return (null, ConsentInteractionStatus.NotFound);
        }

        if (!browserMatches)
        {
            return (null, ConsentInteractionStatus.BrowserMismatch);
        }

        if (request.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return (null, ConsentInteractionStatus.Expired);
        }

        if (request.Status != AuthorizationRequestStatuses.Pending)
        {
            return (null, ConsentInteractionStatus.AlreadyDecided);
        }

        if (request.UserId is not null && request.UserId != session.UserId)
        {
            return (null, ConsentInteractionStatus.UserMismatch);
        }

        return (request, ConsentInteractionStatus.Ok);
    }

    private async Task<AuthorizationRequestDetailsResponse> BuildDetailsAsync(
        AuthorizationRequestRecord request,
        OidcClient client,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var requested = TokenIssuer.SplitScopes(request.RequestedScope);
        var granted = await consents.GetGrantedScopesAsync(userId, client.Id, cancellationToken);
        var offlineGranted = requested.Contains(CardoScopes.OfflineAccess)
                             && await consents.HasOfflineAccessAsync(
                                 userId,
                                 client.Id,
                                 request.ResourceIdentifier,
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
                var isOffline = name == CardoScopes.OfflineAccess;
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
            requested.Contains(CardoScopes.OfflineAccess),
            offlineGranted,
            scopes);
    }
}
