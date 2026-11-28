using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;

namespace Cardo.Identity.Endpoints;

/// <summary>
/// RP-Initiated Logout。有有效 id_token_hint 时只按 sid 移除对应账号，
/// 不影响浏览器中的其他账号；无 hint 时显示同源确认页，避免 GET 退出 CSRF。
/// </summary>
public static class EndSessionEndpoint
{
    public static void MapEndSessionEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapMethods("/connect/endsession", ["GET", "POST"], HandleAsync)
            .AddEndpointFilter<OidcReadyFilter>()
            .RequireRateLimiting(OidcRateLimitPolicies.Revocation);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        SigningKeyService signingKeys,
        ClientStore clients,
        AccountSessionService accounts,
        OidcIssuerAccessor issuerAccessor,
        LogoutConfirmToken logoutTokens,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        var parameters = await ReadParametersAsync(httpContext.Request, cancellationToken);
        if (!IsValidText(parameters.State, 2048) || !IsValidText(parameters.PostLogoutRedirectUri, 2048))
        {
            await OidcHtmlError.WriteAsync(httpContext, "退出请求无效", "参数格式不正确。");
            return Results.Empty;
        }

        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
        var validatedByHint = false;

        if (!string.IsNullOrWhiteSpace(parameters.IdTokenHint))
        {
            var validation = await signingKeys.ValidateIdTokenHintAsync(
                parameters.IdTokenHint,
                issuer,
                parameters.ClientId,
                cancellationToken);

            if (validation.Status == IdTokenHintStatus.Invalid || validation.Hint is null)
            {
                await OidcHtmlError.WriteAsync(httpContext, "退出请求无效", "id_token_hint 无效。");
                return Results.Empty;
            }

            var hint = validation.Hint;
            validatedByHint = true;
            var client = await clients.FindByClientIdAsync(hint.ClientId, cancellationToken);

            if (!string.IsNullOrWhiteSpace(parameters.PostLogoutRedirectUri))
            {
                if (client is null
                    || !client.RedirectUris.Any(uri =>
                        uri.Kind == Data.Entities.OidcRedirectUriKinds.PostLogout
                        && RedirectUriMatcher.Matches(uri.Uri, parameters.PostLogoutRedirectUri, client.Type)))
                {
                    await OidcHtmlError.WriteAsync(httpContext, "退出请求无效", "退出后跳转地址未注册。");
                    return Results.Empty;
                }
            }

            // 过期 hint（签名仍有效）不自动撤销：降级为确认页，避免退出请求直接失败（B37/A17）。
            if (validation.Status == IdTokenHintStatus.Valid)
            {
                var currentSession = AuthorizeSessionReader.Read(httpContext.User);
                var hintedSid = Guid.TryParse(hint.SessionId, out var sid) ? sid : (Guid?)null;
                var hintSubject = Guid.TryParse(hint.Subject, out var subject) ? subject : (Guid?)null;

                if (hintedSid is not null)
                {
                    // 只移除 hint 指向的账号；ownerUserId 限制为 hint 的 sub，避免以管理员语义撤销他人会话。
                    var result = await accounts.EndSessionAsync(
                        httpContext,
                        hintedSid.Value,
                        hintSubject,
                        cancellationToken);

                    // 同账号登录轮换后 hint sid 已被撤销：若 sub 等于当前用户，回退结束当前会话。
                    if (!result.Revoked
                        && currentSession is not null
                        && hintSubject == currentSession.UserId)
                    {
                        await accounts.EndSessionAsync(
                            httpContext,
                            currentSession.Sid,
                            currentSession.UserId,
                            cancellationToken);
                    }
                }
                else if (currentSession is not null && hintSubject == currentSession.UserId)
                {
                    await accounts.EndSessionAsync(
                        httpContext,
                        currentSession.Sid,
                        currentSession.UserId,
                        cancellationToken);
                }

                return Results.Redirect(BuildRedirect(parameters.PostLogoutRedirectUri, parameters.State));
            }
        }

        var requestedClient = validatedByHint || string.IsNullOrWhiteSpace(parameters.ClientId)
            ? null
            : await clients.FindByClientIdAsync(parameters.ClientId, cancellationToken);

        if (!validatedByHint && !string.IsNullOrWhiteSpace(parameters.ClientId) && requestedClient is null)
        {
            await OidcHtmlError.WriteAsync(httpContext, "退出请求无效", "客户端不存在。");
            return Results.Empty;
        }

        if (!validatedByHint && !string.IsNullOrWhiteSpace(parameters.PostLogoutRedirectUri))
        {
            if (requestedClient is null
                || !requestedClient.RedirectUris.Any(uri =>
                    uri.Kind == Data.Entities.OidcRedirectUriKinds.PostLogout
                    && RedirectUriMatcher.Matches(uri.Uri, parameters.PostLogoutRedirectUri, requestedClient.Type)))
            {
                await OidcHtmlError.WriteAsync(httpContext, "退出请求无效", "退出后跳转地址未注册。");
                return Results.Empty;
            }
        }

        var session = AuthorizeSessionReader.Read(httpContext.User);

        if (session is null)
        {
            SessionCookie.Clear(httpContext);
            return Results.Redirect(BuildRedirect(parameters.PostLogoutRedirectUri, parameters.State));
        }

        var confirmed = HttpMethods.IsPost(httpContext.Request.Method)
                        && parameters.Confirm == "1"
                        && logoutTokens.Validate(parameters.ConfirmToken, session.Sid);

        if (confirmed)
        {
            await accounts.EndSessionAsync(
                httpContext,
                session.Sid,
                session.UserId,
                cancellationToken);
            return Results.Redirect(BuildRedirect(parameters.PostLogoutRedirectUri, parameters.State));
        }

        var confirmToken = logoutTokens.Create(session.Sid);

        await OidcLogoutConfirmPage.WriteAsync(
            httpContext,
            httpContext.User.Identity?.Name ?? "当前用户",
            parameters.ClientId,
            parameters.PostLogoutRedirectUri,
            parameters.State,
            confirmToken,
            cancelUrl: BuildRedirect(parameters.PostLogoutRedirectUri, parameters.State));

        return Results.Empty;
    }

    private static async Task<EndSessionParameters> ReadParametersAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (HttpMethods.IsPost(request.Method) && request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            return new EndSessionParameters(
                form["id_token_hint"].ToString(),
                form["client_id"].ToString(),
                form["post_logout_redirect_uri"].ToString(),
                form["state"].ToString(),
                form["confirm"].ToString(),
                form["confirm_token"].ToString());
        }

        var query = request.Query;
        return new EndSessionParameters(
            query["id_token_hint"].ToString(),
            query["client_id"].ToString(),
            query["post_logout_redirect_uri"].ToString(),
            query["state"].ToString(),
            query["confirm"].ToString(),
            query["confirm_token"].ToString());
    }

    private static string BuildRedirect(string? postLogoutRedirectUri, string? state)
    {
        if (string.IsNullOrWhiteSpace(postLogoutRedirectUri))
        {
            return "/";
        }

        if (string.IsNullOrWhiteSpace(state))
        {
            return postLogoutRedirectUri;
        }

        return QueryHelpers.AddQueryString(
            postLogoutRedirectUri,
            new Dictionary<string, string?> { ["state"] = state });
    }

    private static bool IsValidText(string? value, int maxLength)
        => value is null
           || (value.Length <= maxLength && !value.Any(ch => ch is '\r' or '\n' or '\0'));

    private sealed record EndSessionParameters(
        string? IdTokenHint,
        string? ClientId,
        string? PostLogoutRedirectUri,
        string? State,
        string? Confirm,
        string? ConfirmToken);
}
