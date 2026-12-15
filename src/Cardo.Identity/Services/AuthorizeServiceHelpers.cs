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
}
