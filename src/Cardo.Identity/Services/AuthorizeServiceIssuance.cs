using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Services;

public sealed partial class AuthorizeService
{
    private async Task<AuthorizeOutcome> CreateRequestAsync(
        AuthorizeValidation validation,
        AuthorizeSession? session,
        HttpContext httpContext,
        bool forceLogin,
        CancellationToken cancellationToken,
        bool selectAccount = false)
    {
        var requestId = Guid.CreateVersion7();
        var browserNonce = SecureTokens.Create();
        var now = clock.UtcNow;
        var expiresAt = now + RequestLifetime;

        var record = new AuthorizationRequestRecord(
            requestId,
            validation.Client!.Id,
            validation.Client.ClientId,
            session?.UserId,
            session?.Sid,
            validation.RedirectUri!,
            TokenIssuer.JoinScopes(validation.Scopes),
            GrantedScope: null,
            validation.Resource?.Identifier,
            validation.State,
            validation.Nonce,
            validation.CodeChallenge,
            "S256",
            validation.Prompt,
            validation.MaxAge,
            browserNonce,
            AuthorizationRequestStatuses.Pending,
            OfflineAccessGranted: false,
            session?.AuthTime,
            session?.Amr ?? [],
            now,
            expiresAt,
            ConsumedAt: null);

        await requests.CreateAsync(record, cancellationToken);
        requestCookies.Write(httpContext, requestId, browserNonce, expiresAt);

        if (selectAccount)
        {
            return AuthorizeOutcome.Redirect(AuthorizeUrlBuilder.BuildSelectAccount(requestId));
        }

        return forceLogin
            ? AuthorizeOutcome.Redirect(AuthorizeUrlBuilder.BuildLogin(
                requestId,
                reauth: session is not null,
                validation.LoginHint))
            : AuthorizeOutcome.Redirect(AuthorizeUrlBuilder.BuildConsent(requestId));
    }

    private async Task<AuthorizeOutcome> IssueCodeAsync(
        AuthorizeValidation validation,
        AuthorizeSession session,
        ConsentEvaluation consent,
        AuthorizationRequestRecord? request,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var grantedScopes = validation.Scopes
            .Where(scope => scope != CardoScopes.OfflineAccess || consent.OfflineAccessGranted)
            .ToList();

        return await CreateCodeAndRedirectAsync(
            validation.Client!.ClientId,
            session.UserId,
            session.Sid,
            validation.RedirectUri!,
            validation.State,
            grantedScopes,
            validation.Resource?.Identifier,
            validation.Nonce,
            validation.CodeChallenge!,
            session.AuthTime,
            session.Amr,
            consent.OfflineAccessGranted,
            request,
            httpContext,
            cancellationToken);
    }

    private async Task<AuthorizeOutcome> IssueCodeFromRequestAsync(
        AuthorizationRequestRecord request,
        OidcClient client,
        AuthorizeSession session,
        bool offlineAccessGranted,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var scope = request.GrantedScope ?? request.RequestedScope;
        var grantedScopes = TokenIssuer.SplitScopes(scope)
            .Where(item => item != CardoScopes.OfflineAccess || offlineAccessGranted)
            .ToList();

        return await CreateCodeAndRedirectAsync(
            client.ClientId,
            session.UserId,
            session.Sid,
            request.RedirectUri,
            request.State,
            grantedScopes,
            request.ResourceIdentifier,
            request.Nonce,
            request.CodeChallenge!,
            session.AuthTime,
            session.Amr,
            offlineAccessGranted,
            request,
            httpContext,
            cancellationToken);
    }

    private async Task<AuthorizeOutcome> CreateCodeAndRedirectAsync(
        string clientId,
        Guid userId,
        Guid sid,
        string redirectUri,
        string? state,
        IReadOnlyList<string> grantedScopes,
        string? resourceIdentifier,
        string? nonce,
        string codeChallenge,
        DateTimeOffset authTime,
        IReadOnlyList<string> amr,
        bool offlineAccessGranted,
        AuthorizationRequestRecord? request,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var plaintext = OidcTokenGenerator.NewAuthorizationCode();
        var settings = (await settingsStore.GetAsync(cancellationToken)).Oidc;
        var lifetime = Math.Clamp(
            settings.AuthorizationCodeLifetimeSeconds,
            30,
            OidcSettings.MaxAuthorizationCodeLifetimeSeconds);
        var now = clock.UtcNow;

        var record = new AuthorizationCodeRecord(
            Guid.CreateVersion7(),
            SecureTokens.Hash(plaintext),
            clientId,
            userId,
            sid,
            redirectUri,
            TokenIssuer.JoinScopes(grantedScopes),
            resourceIdentifier,
            nonce,
            codeChallenge,
            "S256",
            offlineAccessGranted,
            authTime,
            amr,
            Guid.CreateVersion7(),
            now,
            now.AddSeconds(lifetime),
            UsedAt: null);

        // 先落码、再消费请求：插码失败时请求仍可重试；消费失败则删除刚插入的码。
        await codes.CreateAsync(record, cancellationToken);

        if (request is not null)
        {
            var claimed = await requests.TryClaimAsync(request.RequestId, cancellationToken);

            if (!claimed)
            {
                await codes.DeleteAsync(record.CodeHash, cancellationToken);
                return AuthorizeOutcome.ErrorPage(
                    "授权请求已处理",
                    "该授权请求已使用或已过期，请重新发起授权。");
            }

            requestCookies.Remove(httpContext, request.RequestId);
        }

        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
        return AuthorizeOutcome.Redirect(
            AuthorizeUrlBuilder.BuildSuccess(redirectUri, plaintext, state, issuer));
    }

    private async Task<ConsentEvaluation> EvaluateConsentAsync(
        OidcClient client,
        IReadOnlyList<string> requestedScopes,
        string? prompt,
        Guid userId,
        string? resourceIdentifier,
        CancellationToken cancellationToken)
    {
        var granted = await consents.GetGrantedScopesAsync(userId, client.Id, cancellationToken);
        var offlineGrantedForResource = requestedScopes.Contains(CardoScopes.OfflineAccess)
                                        && await consents.HasOfflineAccessAsync(
                                            userId,
                                            client.Id,
                                            resourceIdentifier,
                                            cancellationToken);

        var missing = requestedScopes.Any(scope =>
            scope == CardoScopes.OfflineAccess
                ? !offlineGrantedForResource
                : client.ConsentMode != OidcConsentModes.Preauthorized && !granted.Contains(scope));

        var needsConsent = PromptSet(prompt).Contains("consent") || missing;
        var offlineGranted = offlineGrantedForResource;

        var grantedScopes = requestedScopes
            .Where(scope => scope != CardoScopes.OfflineAccess || offlineGranted)
            .ToList();

        return new ConsentEvaluation(needsConsent, offlineGranted, grantedScopes);
    }

    private sealed record ConsentEvaluation(
        bool NeedsConsent,
        bool OfflineAccessGranted,
        IReadOnlyList<string> GrantedScopes);
}
