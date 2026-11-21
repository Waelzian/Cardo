using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

/// <summary>OIDC 管理面的输入校验。协议层自身还会再做一次严格校验。</summary>
public static class OidcValidation
{
    public const int ClientIdMaxLength = 64;
    public const int DisplayNameMaxLength = 128;
    public const int DescriptionMaxLength = 512;
    public const int ScopeNameMaxLength = 128;
    public const int RedirectUriMaxLength = 2048;

    public static void ValidateClientId(string clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw BusinessErrorException.Invalid("invalid_client_id", "client_id 不能为空。");
        }

        var value = clientId.Trim();
        if (value.Length is < 3 or > ClientIdMaxLength)
        {
            throw BusinessErrorException.Invalid(
                "invalid_client_id",
                $"client_id 长度需在 3 到 {ClientIdMaxLength} 个字符之间。");
        }

        if (!IsLowerAlphaNumeric(value[0]))
        {
            throw BusinessErrorException.Invalid("invalid_client_id", "client_id 必须以小写字母或数字开头。");
        }

        foreach (var ch in value)
        {
            if (!IsLowerAlphaNumeric(ch) && ch is not ('.' or '_' or '-'))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_client_id",
                    "client_id 只能包含小写字母、数字、点、下划线和连字符。");
            }
        }
    }

    public static void ValidateClientInput(
        string displayName,
        string? description,
        string type,
        string consentMode,
        bool allowOfflineAccess,
        IReadOnlyList<string> redirectUris,
        IReadOnlyList<string> postLogoutRedirectUris,
        int? accessTokenLifetimeSeconds,
        int? idTokenLifetimeSeconds,
        int? refreshTokenLifetimeDays)
    {
        if (!OidcClientTypes.IsValid(type))
        {
            throw BusinessErrorException.Invalid("invalid_client_type", "客户端类型无效。");
        }

        if (!OidcConsentModes.IsValid(consentMode))
        {
            throw BusinessErrorException.Invalid("invalid_consent_mode", "同意模式无效。");
        }

        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > DisplayNameMaxLength)
        {
            throw BusinessErrorException.Invalid(
                "invalid_display_name",
                $"显示名称不能为空且不能超过 {DisplayNameMaxLength} 个字符。");
        }

        if (description?.Trim().Length > DescriptionMaxLength)
        {
            throw BusinessErrorException.Invalid(
                "invalid_description",
                $"描述不能超过 {DescriptionMaxLength} 个字符。");
        }

        if (!OidcClientTypes.AllowsRefreshToken(type) && allowOfflineAccess)
        {
            throw BusinessErrorException.Invalid(
                "invalid_offline_access",
                "该客户端类型不能使用 refresh token，不能启用离线访问。");
        }

        var requiresRedirect = type is OidcClientTypes.Web or OidcClientTypes.Spa or OidcClientTypes.Native;
        if (requiresRedirect && redirectUris.Count == 0)
        {
            throw BusinessErrorException.Invalid("missing_redirect_uri", "该客户端类型至少需要一个回调地址。");
        }

        if (!requiresRedirect && redirectUris.Count > 0)
        {
            throw BusinessErrorException.Invalid("invalid_redirect_uri", "该客户端类型不接受回调地址。");
        }

        foreach (var uri in redirectUris)
        {
            ValidateRedirectUri(uri);
        }

        foreach (var uri in postLogoutRedirectUris)
        {
            ValidateRedirectUri(uri);
        }

        ValidateLifetime(
            accessTokenLifetimeSeconds,
            60,
            OidcSettings.MaxAccessTokenLifetimeSeconds,
            "access token 有效期");
        ValidateLifetime(
            idTokenLifetimeSeconds,
            60,
            OidcSettings.MaxIdTokenLifetimeSeconds,
            "ID token 有效期");
        ValidateLifetime(
            refreshTokenLifetimeDays,
            1,
            OidcSettings.MaxRefreshTokenLifetimeDays,
            "refresh token 有效期");
    }

    public static void ValidateRedirectUri(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > RedirectUriMaxLength)
        {
            throw BusinessErrorException.Invalid("invalid_redirect_uri", "回调地址格式不正确。");
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            throw BusinessErrorException.Invalid("invalid_redirect_uri", "回调地址必须是绝对 URI。");
        }

        if (!string.IsNullOrEmpty(uri.Fragment))
        {
            throw BusinessErrorException.Invalid("invalid_redirect_uri", "回调地址不能包含片段。");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            throw BusinessErrorException.Invalid("invalid_redirect_uri", "回调地址不能包含用户信息。");
        }

        if (uri.Scheme == "https")
        {
            return;
        }

        if (uri.Scheme == "http" && IsLoopback(uri.Host))
        {
            return;
        }

        throw BusinessErrorException.Invalid(
            "invalid_redirect_uri",
            "回调地址必须使用 https；只有回环地址允许 http。");
    }

    public static void ValidateResourceIdentifier(string value)
    {
        var trimmed = value.Trim();
        if (!CardoResourceIdentifiers.IsValid(trimmed))
        {
            throw BusinessErrorException.Invalid(
                "invalid_resource_identifier",
                "资源标识符必须是 urn:cardo:resource:<slug>。");
        }

        var slug = trimmed[CardoResourceIdentifiers.Prefix.Length..];
        if (!IsLowerAlphaNumeric(slug[0]) || slug.Any(ch => !IsLowerAlphaNumeric(ch) && ch is not ('.' or '_' or '-')))
        {
            throw BusinessErrorException.Invalid(
                "invalid_resource_identifier",
                "资源 slug 只能包含小写字母、数字、点、下划线和连字符。");
        }
    }

    public static void ValidateScopeName(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length is 0 or > ScopeNameMaxLength)
        {
            throw BusinessErrorException.Invalid(
                "invalid_scope_name",
                $"Scope 名长度需在 1 到 {ScopeNameMaxLength} 个字符之间。");
        }

        if (!char.IsAsciiLetterOrDigit(trimmed[0]))
        {
            throw BusinessErrorException.Invalid("invalid_scope_name", "Scope 名必须以字母或数字开头。");
        }

        foreach (var ch in trimmed)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '_' or ':' or '-'))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_scope_name",
                    "Scope 名只能包含字母、数字、点、下划线、冒号和连字符。");
            }
        }
    }

    public static void ValidateDisplayName(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > DisplayNameMaxLength)
        {
            throw BusinessErrorException.Invalid(
                "invalid_display_name",
                $"{field}不能为空且不能超过 {DisplayNameMaxLength} 个字符。");
        }
    }

    public static void ValidateDescription(string? value)
    {
        if (value?.Trim().Length > DescriptionMaxLength)
        {
            throw BusinessErrorException.Invalid(
                "invalid_description",
                $"描述不能超过 {DescriptionMaxLength} 个字符。");
        }
    }

    private static void ValidateLifetime(int? value, int min, int max, string name)
    {
        if (value is null)
        {
            return;
        }

        if (value < min || value > max)
        {
            throw BusinessErrorException.Invalid(
                "invalid_lifetime",
                $"{name}需在 {min} 到 {max} 之间。");
        }
    }

    private static bool IsLoopback(string host)
        => host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
           || host == "127.0.0.1"
           || host == "::1"
           || host == "[::1]";

    private static bool IsLowerAlphaNumeric(char ch)
        => ch is >= 'a' and <= 'z' or >= '0' and <= '9';
}
