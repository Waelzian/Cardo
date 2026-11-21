using Microsoft.AspNetCore.WebUtilities;

namespace Cardo.Identity.Services;

/// <summary>授权端点跳转 URL 的统一构造。错误响应带 iss，见 RFC 9207。</summary>
public static class AuthorizeUrlBuilder
{
    public static string BuildSuccess(string redirectUri, string code, string? state, string issuer)
    {
        var parameters = new Dictionary<string, string?> { ["code"] = code, ["iss"] = issuer };
        if (!string.IsNullOrEmpty(state))
        {
            parameters["state"] = state;
        }

        return QueryHelpers.AddQueryString(redirectUri, parameters);
    }

    public static string BuildError(
        string redirectUri,
        string? state,
        string error,
        string? description,
        string issuer)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["error"] = error,
            ["iss"] = issuer,
        };

        if (!string.IsNullOrEmpty(description))
        {
            parameters["error_description"] = description;
        }

        if (!string.IsNullOrEmpty(state))
        {
            parameters["state"] = state;
        }

        return QueryHelpers.AddQueryString(redirectUri, parameters);
    }

    public static string BuildLogin(Guid requestId, bool reauth, string? loginHint)
    {
        var returnUrl = $"/connect/authorize?request_id={requestId:D}";
        var url = $"/login?returnUrl={Uri.EscapeDataString(returnUrl)}";

        if (reauth)
        {
            url += "&reauth=1";
        }

        if (!string.IsNullOrWhiteSpace(loginHint))
        {
            url += $"&login_hint={Uri.EscapeDataString(loginHint)}";
        }

        return url;
    }

    public static string BuildConsent(Guid requestId) => $"/consent?request_id={requestId:D}";

    public static string BuildSelectAccount(Guid requestId)
        => $"/select-account?request_id={requestId:D}";
}
