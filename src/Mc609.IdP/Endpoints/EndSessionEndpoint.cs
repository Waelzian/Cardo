using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;

namespace Mc609.IdP.Endpoints;

/// <summary>
/// RP-Initiated Logout。有有效 id_token_hint 时按 sid 撤销；
/// 无 hint 时显示同源确认页，避免 GET 退出 CSRF。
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
        SessionStore sessions,
        TokenRevocationStore revocations,
        OidcIssuerAccessor issuerAccessor,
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

        if (!string.IsNullOrWhiteSpace(parameters.IdTokenHint))
        {
            var hint = await signingKeys.ValidateIdTokenHintAsync(
                parameters.IdTokenHint,
                issuer,
                parameters.ClientId,
                cancellationToken);

            if (hint is null)
            {
                await OidcHtmlError.WriteAsync(httpContext, "退出请求无效", "id_token_hint 无效或已过期。");
                return Results.Empty;
            }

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

            if (Guid.TryParse(hint.SessionId, out var sid))
            {
                await sessions.RevokeAsync(sid, ownerUserId: null, cancellationToken);
                await revocations.RevokeBySessionAsync(sid, cancellationToken);
            }
            else
            {
                var current = AuthorizeSessionReader.Read(httpContext.User);
                if (current is not null && current.UserId.ToString() == hint.Subject)
                {
                    await sessions.RevokeAsync(current.Sid, current.UserId, cancellationToken);
                    await revocations.RevokeBySessionAsync(current.Sid, cancellationToken);
                }
            }

            SessionCookie.Clear(httpContext);
            return Results.Redirect(BuildRedirect(parameters.PostLogoutRedirectUri, parameters.State));
        }

        var requestedClient = string.IsNullOrWhiteSpace(parameters.ClientId)
            ? null
            : await clients.FindByClientIdAsync(parameters.ClientId, cancellationToken);

        if (!string.IsNullOrWhiteSpace(parameters.ClientId) && requestedClient is null)
        {
            await OidcHtmlError.WriteAsync(httpContext, "退出请求无效", "客户端不存在。");
            return Results.Empty;
        }

        if (!string.IsNullOrWhiteSpace(parameters.PostLogoutRedirectUri))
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

        if (parameters.Confirm != "1")
        {
            if (session is null)
            {
                SessionCookie.Clear(httpContext);
                return Results.Redirect(BuildRedirect(parameters.PostLogoutRedirectUri, parameters.State));
            }

            await OidcLogoutConfirmPage.WriteAsync(
                httpContext,
                httpContext.User.Identity?.Name ?? "当前用户",
                parameters.ClientId,
                parameters.PostLogoutRedirectUri,
                parameters.State);

            return Results.Empty;
        }

        if (session is not null)
        {
            await sessions.RevokeAsync(session.Sid, session.UserId, cancellationToken);
            await revocations.RevokeBySessionAsync(session.Sid, cancellationToken);
        }

        SessionCookie.Clear(httpContext);
        return Results.Redirect(BuildRedirect(parameters.PostLogoutRedirectUri, parameters.State));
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
                form["confirm"].ToString());
        }

        var query = request.Query;
        return new EndSessionParameters(
            query["id_token_hint"].ToString(),
            query["client_id"].ToString(),
            query["post_logout_redirect_uri"].ToString(),
            query["state"].ToString(),
            query["confirm"].ToString());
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
        string? Confirm);
}
