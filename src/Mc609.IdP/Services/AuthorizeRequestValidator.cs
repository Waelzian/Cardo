using System.Globalization;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Security;
using Mc609.IdP.Stores;
using Mc609.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Services;

/// <summary>
/// 授权请求校验。先确定 client 与 redirect_uri，再校验协议参数；
/// 只有这两者可信时才允许把错误重定向回客户端。
/// </summary>
public sealed class AuthorizeRequestValidator(ClientStore clients, Mc609DbContext db)
{
    private static readonly string[] OtherSecurityParameters =
    [
        "response_type", "response_mode", "scope", "resource", "state", "nonce",
        "code_challenge", "code_challenge_method", "prompt", "max_age", "login_hint",
        "acr_values", "claims", "request", "request_uri",
    ];

    private static readonly HashSet<string> AllowedPrompts = new(StringComparer.Ordinal)
    {
        "none", "login", "consent", "select_account",
    };

    public async Task<AuthorizeValidation> ValidateAsync(
        IQueryCollection query,
        CancellationToken cancellationToken)
    {
        if (IsDuplicate(query, "client_id") || IsDuplicate(query, "redirect_uri"))
        {
            return AuthorizeValidation.Fail("invalid_request", "请求包含重复参数。");
        }

        var clientId = Get(query, "client_id");
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return AuthorizeValidation.Fail("invalid_request", "缺少 client_id。");
        }

        var client = await clients.FindByClientIdAsync(clientId, cancellationToken);
        if (client is null)
        {
            return AuthorizeValidation.Fail("invalid_request", "客户端不存在或未配置。");
        }

        var redirectRaw = Get(query, "redirect_uri");
        var registered = client.RedirectUris
            .Where(x => x.Kind == OidcRedirectUriKinds.Redirect)
            .Select(x => x.Uri)
            .ToList();

        string? redirectUri;
        if (string.IsNullOrWhiteSpace(redirectRaw))
        {
            if (registered.Count != 1)
            {
                return AuthorizeValidation.Fail("invalid_request", "缺少 redirect_uri。");
            }

            redirectUri = registered[0];
        }
        else
        {
            redirectUri = registered.FirstOrDefault(uri =>
                RedirectUriMatcher.Matches(uri, redirectRaw, client.Type));
        }

        if (redirectUri is null)
        {
            return AuthorizeValidation.Fail("invalid_request", "redirect_uri 未注册。");
        }

        var state = Get(query, "state");
        if (!IsValidText(state, 2048))
        {
            return Fail("invalid_request", "state 格式不正确。", client, redirectUri, state);
        }

        foreach (var name in OtherSecurityParameters)
        {
            if (IsDuplicate(query, name))
            {
                return Fail("invalid_request", $"参数 {name} 重复。", client, redirectUri, state);
            }
        }

        if (!client.Enabled || !OidcClientTypes.AllowsAuthorizationCode(client.Type))
        {
            return Fail("unauthorized_client", "该客户端不能使用授权码流程。", client, redirectUri, state);
        }

        var responseType = Get(query, "response_type");
        if (string.IsNullOrWhiteSpace(responseType))
        {
            return Fail("invalid_request", "缺少 response_type。", client, redirectUri, state);
        }

        if (!string.Equals(responseType, "code", StringComparison.Ordinal))
        {
            return Fail("unsupported_response_type", "只支持 response_type=code。", client, redirectUri, state);
        }

        var responseMode = Get(query, "response_mode");
        if (!string.IsNullOrWhiteSpace(responseMode) && responseMode != "query")
        {
            return Fail("unsupported_response_mode", "只支持 response_mode=query。", client, redirectUri, state);
        }

        if (query.ContainsKey("request"))
        {
            return Fail("request_not_supported", "不支持 request 参数。", client, redirectUri, state);
        }

        if (query.ContainsKey("request_uri"))
        {
            return Fail("request_uri_not_supported", "不支持 request_uri 参数。", client, redirectUri, state);
        }

        if (query.ContainsKey("acr_values") || query.ContainsKey("claims"))
        {
            return Fail("invalid_request", "暂不支持 acr_values 或 claims 参数。", client, redirectUri, state);
        }

        var codeChallenge = Get(query, "code_challenge");
        var codeChallengeMethod = Get(query, "code_challenge_method");
        if (string.IsNullOrWhiteSpace(codeChallenge)
            || !string.Equals(codeChallengeMethod, PkceValidator.MethodS256, StringComparison.Ordinal)
            || !PkceValidator.IsValidChallenge(codeChallenge))
        {
            return Fail("invalid_request", "必须使用 PKCE S256。", client, redirectUri, state);
        }

        var (prompt, promptError) = ParsePrompt(Get(query, "prompt"));
        if (promptError is not null)
        {
            return Fail("invalid_request", promptError, client, redirectUri, state);
        }

        if (prompt.Contains("select_account", StringComparison.Ordinal))
        {
            return Fail(
                "account_selection_required",
                "单组织模型下不提供账号选择。",
                client,
                redirectUri,
                state);
        }

        var (maxAge, maxAgeError) = ParseMaxAge(Get(query, "max_age"));
        if (maxAgeError is not null)
        {
            return Fail("invalid_request", maxAgeError, client, redirectUri, state);
        }

        var nonce = Get(query, "nonce");
        if (!IsValidText(nonce, 512))
        {
            return Fail("invalid_request", "nonce 格式不正确。", client, redirectUri, state);
        }

        var loginHint = Get(query, "login_hint");
        if (!IsValidText(loginHint, 256))
        {
            return Fail("invalid_request", "login_hint 格式不正确。", client, redirectUri, state);
        }

        var scopeRaw = Get(query, "scope");
        if (string.IsNullOrWhiteSpace(scopeRaw))
        {
            return Fail("invalid_scope", "scope 不能为空。", client, redirectUri, state);
        }

        var scopeNames = scopeRaw
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (scopeNames.Any(name => !IsValidScopeName(name)))
        {
            return Fail("invalid_scope", "scope 格式不正确。", client, redirectUri, state);
        }

        var scopeRows = await db.OidcScopes
            .AsNoTracking()
            .Where(x => scopeNames.Contains(x.Name))
            .ToListAsync(cancellationToken);

        if (scopeRows.Count != scopeNames.Count)
        {
            return Fail("invalid_scope", "请求包含不存在的 scope。", client, redirectUri, state);
        }

        var allowedScopeNames = client.AllowedScopes
            .Where(x => x.Scope is not null)
            .Select(x => x.Scope!.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (scopeNames.Any(name => !allowedScopeNames.Contains(name)))
        {
            return Fail("invalid_scope", "请求超出客户端允许的 scope 上限。", client, redirectUri, state);
        }

        if (scopeNames.Contains(Mc609Scopes.OfflineAccess, StringComparer.Ordinal))
        {
            if (!client.AllowOfflineAccess
                || !OidcClientTypes.AllowsRefreshToken(client.Type)
                || scopeNames.Count == 1)
            {
                return Fail("invalid_scope", "offline_access 不能单独使用或未被允许。", client, redirectUri, state);
            }
        }

        var scopeMap = scopeRows.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var resourceIdentifier = Get(query, "resource");
        OidcResource? resource = null;

        if (!string.IsNullOrWhiteSpace(resourceIdentifier))
        {
            if (!Mc609ResourceIdentifiers.IsValid(resourceIdentifier))
            {
                return Fail("invalid_target", "resource 标识符格式不正确。", client, redirectUri, state);
            }

            resource = await db.OidcResources
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Identifier == resourceIdentifier, cancellationToken);

            if (resource is null || !resource.Enabled
                || client.AllowedResources.All(x => x.ResourceId != resource.Id))
            {
                return Fail("invalid_target", "resource 不存在或未授权给该客户端。", client, redirectUri, state);
            }

            var resourceScopes = scopeNames
                .Where(name => !Mc609Scopes.IsPlatformScope(name))
                .ToList();

            if (resourceScopes.Count == 0)
            {
                return Fail("invalid_scope", "resource 需要至少一个对应的业务 scope。", client, redirectUri, state);
            }

            if (resourceScopes.Any(name => scopeMap[name].ResourceId != resource.Id))
            {
                return Fail("invalid_scope", "scope 与 resource 不匹配。", client, redirectUri, state);
            }
        }
        else if (scopeNames.Any(name => scopeMap[name].ResourceId is not null))
        {
            return Fail("invalid_scope", "业务 scope 必须同时指定 resource。", client, redirectUri, state);
        }

        return new AuthorizeValidation(
            client,
            redirectUri,
            state,
            nonce,
            codeChallenge,
            prompt,
            maxAge,
            loginHint,
            scopeNames,
            resource,
            null,
            null,
            true);
    }

    private static (string Prompt, string? Error) ParsePrompt(string? raw)
    {
        if (raw is null)
        {
            return (string.Empty, null);
        }

        if (raw.Length > 128)
        {
            return (string.Empty, "prompt 过长。");
        }

        var parts = raw
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (parts.Count == 0)
        {
            return (string.Empty, "prompt 不能为空。");
        }

        if (parts.Any(part => !AllowedPrompts.Contains(part)))
        {
            return (string.Empty, "prompt 包含不支持的值。");
        }

        if (parts.Contains("none", StringComparer.Ordinal) && parts.Count > 1)
        {
            return (string.Empty, "prompt=none 不能与其他值同时使用。");
        }

        return (string.Join(' ', parts), null);
    }

    private static (int? MaxAge, string? Error) ParseMaxAge(string? raw)
    {
        if (raw is null)
        {
            return (null, null);
        }

        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 0)
        {
            return (null, "max_age 必须是非负整数。");
        }

        return (value, null);
    }

    private static bool IsValidScopeName(string name)
    {
        if (name.Length is 0 or > 128 || !char.IsAsciiLetterOrDigit(name[0]))
        {
            return false;
        }

        return name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or ':' or '-');
    }

    private static bool IsValidText(string? value, int maxLength)
    {
        if (value is null)
        {
            return true;
        }

        return value.Length <= maxLength
               && !value.Any(ch => ch is '\r' or '\n' or '\0');
    }

    private static string? Get(IQueryCollection query, string name)
        => query.TryGetValue(name, out var values) ? values.ToString() : null;

    private static bool IsDuplicate(IQueryCollection query, string name)
        => query.TryGetValue(name, out var values) && values.Count > 1;

    private static AuthorizeValidation Fail(
        string error,
        string description,
        OidcClient client,
        string redirectUri,
        string? state)
        => AuthorizeValidation.Fail(error, description, canRedirect: true, client, redirectUri, state);
}
