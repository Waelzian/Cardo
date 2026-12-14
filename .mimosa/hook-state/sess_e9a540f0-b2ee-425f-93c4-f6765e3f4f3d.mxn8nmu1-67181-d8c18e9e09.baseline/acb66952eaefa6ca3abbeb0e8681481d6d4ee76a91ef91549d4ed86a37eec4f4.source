using Cardo.Data.Entities;

namespace Cardo.Identity.Security;

/// <summary>
/// redirect_uri 匹配。默认精确字符串匹配；native 回环地址允许端口不同（RFC 8252）。
/// 不对路径、查询做任何规范化，避免 URL 解析差异带来的绕过。
/// </summary>
public static class RedirectUriMatcher
{
    public static bool Matches(string registered, string requested, string clientType)
    {
        if (string.Equals(registered, requested, StringComparison.Ordinal))
        {
            return true;
        }

        if (clientType != OidcClientTypes.Native)
        {
            return false;
        }

        if (!Uri.TryCreate(registered, UriKind.Absolute, out var expected)
            || !Uri.TryCreate(requested, UriKind.Absolute, out var actual))
        {
            return false;
        }

        if (expected.Scheme != "http"
            || actual.Scheme != "http"
            || !IsLoopback(expected.Host)
            || !IsLoopback(actual.Host))
        {
            return false;
        }

        return string.Equals(expected.AbsolutePath, actual.AbsolutePath, StringComparison.Ordinal)
               && string.Equals(expected.Query, actual.Query, StringComparison.Ordinal)
               && string.Equals(expected.Fragment, actual.Fragment, StringComparison.Ordinal);
    }

    private static bool IsLoopback(string host)
        => host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
           || host == "127.0.0.1"
           || host == "::1"
           || host == "[::1]";
}
