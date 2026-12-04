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

/// <summary>
/// 授权端点状态机。新请求先校验，再按“登录 → 重新认证 → 同意 → 发码”推进；
/// 交互请求保存为 authorization_requests，用浏览器 nonce 绑定。
/// </summary>
public sealed class AuthorizeService(
    AuthorizeRequestValidator validator,
    ClientStore clients,
    AuthorizationRequestStore requests,
    AuthorizationCodeStore codes,
    ConsentService consents,
    OidcIssuerAccessor issuerAccessor,
    IdpSettingsStore settingsStore,
    AuthorizationRequestCookie requestCookies,
    IClock clock)
{
    private static readonly TimeSpan RequestLifetime = TimeSpan.FromMinutes(10);

    public async Task<AuthorizeOutcome> StartAsync(
        IQueryCollection query,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.Succeeded)
        {
            return await ValidationErrorAsync(validation, cancellationToken);
        }

        var prompt = PromptSet(validation.Prompt);
        var noUi = prompt.Contains("none");
        var session = AuthorizeSessionReader.Read(httpContext.User);

        if (session is null)
        {
            return noUi
                ? await RedirectErrorAsync(validation, "login_required", "需要用户登录。", cancellationToken)
                : await CreateRequestAsync(validation, null, httpContext, forceLogin: true, cancellationToken);
        }

        var requiresReauth = RequiresReauth(
            prompt,
            validation.MaxAge,
            session.AuthTime,
            requestCreatedAt: null,
            requestSid: null,
            currentSid: session.Sid);

        // 已有会话时先让用户选择账号；若同时要求重新认证，登录表单本身就是账号选择，
        // 不再叠加选择页（避免同一个请求重复弹两次）。
        if (prompt.Contains("select_account") && !requiresReauth)
        {
            return await CreateRequestAsync(
                validation,
                session: null,
                httpContext,
                forceLogin: false,
                cancellationToken,
                selectAccount: true);
        }

        if (requiresReauth)
        {
            return noUi
                ? await RedirectErrorAsync(validation, "login_required", "需要重新认证。", cancellationToken)
                : await CreateRequestAsync(validation, session, httpContext, forceLogin: true, cancellationToken);
        }

        var consent = await EvaluateConsentAsync(
            validation.Client!,
            validation.Scopes,
            validation.Prompt,
            session.UserId,
            validation.Resource?.Identifier,
            cancellationToken);

        if (consent.NeedsConsent)
        {
            return noUi
                ? await RedirectErrorAsync(validation, "consent_required", "需要用户同意。", cancellationToken)
                : await CreateRequestAsync(validation, session, httpContext, forceLogin: false, cancellationToken);
        }

        // 预授权客户端不经过同意页，补写同意行；已记住的用户同意重复写入是幂等的。
        await consents.GrantAsync(
            session.UserId,
            validation.Client!.Id,
            consent.GrantedScopes,
            validation.Client.ConsentMode == OidcConsentModes.Preauthorized
                ? OidcConsentSources.Preauthorized
                : OidcConsentSources.User,
            validation.Resource?.Identifier,
            cancellationToken);

        return await IssueCodeAsync(validation, session, consent, request: null, httpContext, cancellationToken);
    }

    public async Task<AuthorizeOutcome> ContinueAsync(
        Guid requestId,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(requestId, cancellationToken);
        if (request is null)
        {
            return AuthorizeOutcome.ErrorPage("授权请求无效", "找不到该授权请求。");
        }

        if (!requestCookies.Matches(httpContext, requestId, request.BrowserNonce))
        {
            return AuthorizeOutcome.ErrorPage("授权请求无效", "浏览器校验失败，请重新发起登录。");
        }

        var client = await clients.FindByClientIdAsync(request.ClientId, cancellationToken);
        if (client is null)
        {
            return AuthorizeOutcome.ErrorPage("授权请求无效", "客户端不存在。");
        }

        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);

        if (request.ExpiresAt <= clock.UtcNow)
        {
            return ErrorRedirectAsync(
                request.RedirectUri,
                request.State,
                "invalid_request",
                "授权请求已过期。",
                issuer);
        }

        if (request.Status == AuthorizationRequestStatuses.Denied)
        {
            requestCookies.Remove(httpContext, requestId);
            return AuthorizeOutcome.Redirect(AuthorizeUrlBuilder.BuildError(
                request.RedirectUri,
                request.State,
                "access_denied",
                "用户拒绝了授权请求。",
                issuer));
        }

        var session = AuthorizeSessionReader.Read(httpContext.User);

        if (request.Status == AuthorizationRequestStatuses.Approved)
        {
            if (session is null)
            {
                return AuthorizeOutcome.Redirect(
                    AuthorizeUrlBuilder.BuildLogin(requestId, reauth: false, loginHint: null));
            }

            if (request.UserId is not null && request.UserId != session.UserId)
            {
                return AuthorizeOutcome.ErrorPage("授权请求无效", "当前登录用户与授权请求不一致。");
            }

            if (!client.Enabled || !OidcClientTypes.AllowsAuthorizationCode(client.Type))
            {
                return ErrorRedirectAsync(
                    request.RedirectUri,
                    request.State,
                    "unauthorized_client",
                    "该客户端当前不可用。",
                    issuer);
            }

            // 同意操作不等于完成重新认证：approved 状态也必须满足 prompt=login / max_age。
            if (RequiresReauth(
                    PromptSet(request.Prompt),
                    request.MaxAge,
                    session.AuthTime,
                    request.CreatedAt,
                    request.Sid,
                    session.Sid))
            {
                return AuthorizeOutcome.Redirect(
                    AuthorizeUrlBuilder.BuildLogin(requestId, reauth: true, loginHint: null));
            }

            return await IssueCodeFromRequestAsync(
                request,
                client,
                session,
                request.OfflineAccessGranted,
                httpContext,
                cancellationToken);
        }

        if (request.Status != AuthorizationRequestStatuses.Pending)
        {
            return AuthorizeOutcome.ErrorPage("授权请求无效", "授权请求状态不可继续。");
        }

        if (!client.Enabled || !OidcClientTypes.AllowsAuthorizationCode(client.Type))
        {
            return ErrorRedirectAsync(
                request.RedirectUri,
                request.State,
                "unauthorized_client",
                "该客户端不能使用授权码流程。",
                issuer);
        }

        var prompt = PromptSet(request.Prompt);
        var noUi = prompt.Contains("none");

        if (session is null)
        {
            return noUi
                ? ErrorRedirectAsync(
                    request.RedirectUri,
                    request.State,
                    "login_required",
                    "需要用户登录。",
                    issuer)
                : AuthorizeOutcome.Redirect(
                    AuthorizeUrlBuilder.BuildLogin(requestId, reauth: false, loginHint: null));
        }

        var bound = await requests.BindUserAsync(
            requestId,
            session.UserId,
            session.AuthTime,
            session.Amr,
            cancellationToken);

        if (!bound)
        {
            return AuthorizeOutcome.ErrorPage("授权请求无效", "当前登录用户与授权请求不一致。");
        }

        if (RequiresReauth(
                prompt,
                request.MaxAge,
                session.AuthTime,
                request.CreatedAt,
                request.Sid,
                session.Sid))
        {
            return noUi
                ? ErrorRedirectAsync(
                    request.RedirectUri,
                    request.State,
                    "login_required",
                    "需要重新认证。",
                    issuer)
                : AuthorizeOutcome.Redirect(
                    AuthorizeUrlBuilder.BuildLogin(requestId, reauth: true, loginHint: null));
        }

        var evaluation = await EvaluateConsentAsync(
            client,
            TokenIssuer.SplitScopes(request.RequestedScope),
            request.Prompt,
            session.UserId,
            request.ResourceIdentifier,
            cancellationToken);

        if (evaluation.NeedsConsent)
        {
            return noUi
                ? ErrorRedirectAsync(
                    request.RedirectUri,
                    request.State,
                    "consent_required",
                    "需要用户同意。",
                    issuer)
                : AuthorizeOutcome.Redirect(AuthorizeUrlBuilder.BuildConsent(requestId));
        }

        // 预授权客户端不会经过同意页，这里补写同意行，门户才能列出完整授权。
        // 用户已记住的同意也会走这里，重复写入是幂等的。
        await consents.GrantAsync(
            session.UserId,
            client.Id,
            evaluation.GrantedScopes,
            client.ConsentMode == OidcConsentModes.Preauthorized
                ? OidcConsentSources.Preauthorized
                : OidcConsentSources.User,
            request.ResourceIdentifier,
            cancellationToken);

        // 同意被记住时不会写入请求行的 offline_access_granted，这里以本次评估结果为准。
        return await IssueCodeFromRequestAsync(
            request,
            client,
            session,
            evaluation.OfflineAccessGranted,
            httpContext,
            cancellationToken);
    }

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

    private bool RequiresReauth(
        HashSet<string> prompt,
        int? maxAge,
        DateTimeOffset authTime,
        DateTimeOffset? requestCreatedAt,
        Guid? requestSid,
        Guid currentSid)
    {
        // 交互重认证会由 A08 轮换出新的 sid。用 sid 变化判定，避免
        // auth_time 只有秒精度时与带亚秒的 request.created_at 比较产生误判。
        var reauthenticated = requestCreatedAt is not null
                              && (requestSid is null || requestSid.Value != currentSid);

        if (prompt.Contains("login"))
        {
            return !reauthenticated;
        }

        if (maxAge is null)
        {
            return false;
        }

        if (reauthenticated)
        {
            return false;
        }

        return (clock.UtcNow - authTime).TotalSeconds > maxAge.Value;
    }

    private async Task<AuthorizeOutcome> ValidationErrorAsync(
        AuthorizeValidation validation,
        CancellationToken cancellationToken)
    {
        if (validation.CanRedirect
            && validation.RedirectUri is not null
            && validation.Error is not null)
        {
            return await RedirectErrorAsync(
                validation,
                validation.Error,
                validation.ErrorDescription,
                cancellationToken);
        }

        return AuthorizeOutcome.ErrorPage(
            "授权请求无效",
            validation.ErrorDescription ?? "授权请求参数不正确。");
    }

    private Task<AuthorizeOutcome> RedirectErrorAsync(
        AuthorizeValidation validation,
        string error,
        string? description,
        CancellationToken cancellationToken)
        => ErrorRedirectAsync(
            validation.RedirectUri!,
            validation.State,
            error,
            description,
            cancellationToken);

    private async Task<AuthorizeOutcome> ErrorRedirectAsync(
        string redirectUri,
        string? state,
        string error,
        string? description,
        CancellationToken cancellationToken)
    {
        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
        return ErrorRedirectAsync(redirectUri, state, error, description, issuer);
    }

    private static AuthorizeOutcome ErrorRedirectAsync(
        string redirectUri,
        string? state,
        string error,
        string? description,
        string issuer)
        => AuthorizeOutcome.Redirect(
            AuthorizeUrlBuilder.BuildError(redirectUri, state, error, description, issuer));

    private static HashSet<string> PromptSet(string? prompt)
        => (prompt ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);

    private sealed record ConsentEvaluation(
        bool NeedsConsent,
        bool OfflineAccessGranted,
        IReadOnlyList<string> GrantedScopes);
}
