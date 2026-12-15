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
}
