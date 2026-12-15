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
public sealed partial class AuthorizeService
{
    private static readonly TimeSpan RequestLifetime = TimeSpan.FromMinutes(10);

    private readonly AuthorizeRequestValidator validator;
    private readonly ClientStore clients;
    private readonly AuthorizationRequestStore requests;
    private readonly AuthorizationCodeStore codes;
    private readonly ConsentService consents;
    private readonly OidcIssuerAccessor issuerAccessor;
    private readonly IdpSettingsStore settingsStore;
    private readonly AuthorizationRequestCookie requestCookies;
    private readonly IClock clock;

    public AuthorizeService(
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
        this.validator = validator;
        this.clients = clients;
        this.requests = requests;
        this.codes = codes;
        this.consents = consents;
        this.issuerAccessor = issuerAccessor;
        this.settingsStore = settingsStore;
        this.requestCookies = requestCookies;
        this.clock = clock;
    }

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
}
