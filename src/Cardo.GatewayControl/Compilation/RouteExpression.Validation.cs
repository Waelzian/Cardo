using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

public static partial class RouteExpression
{
    public static string ToParameterizedRegex(string path)
    {
        var segments = path.Split('/');
        var parts = new List<string>();

        foreach (var segment in segments)
        {
            if (segment.Length == 0)
            {
                continue;
            }

            if (segment.StartsWith(':'))
            {
                var name = segment[1..];
                if (name.Length == 0 || !name.All(ch => char.IsLetterOrDigit(ch) || ch is '_'))
                {
                    throw Invalid("invalid_path_parameter", $"参数化路径段 {segment} 不合法。");
                }

                parts.Add("([^/]+)");
                continue;
            }

            if (segment.Contains(':'))
            {
                throw Invalid("invalid_path_parameter", "参数化路径段必须以 :名称 独立成段。");
            }

            parts.Add(Regex.Escape(segment));
        }

        return parts.Count == 0 ? "^/$" : "^/" + string.Join('/', parts) + "$";
    }

    public static void ValidateRegex(string pattern)
    {
        if (pattern.Length is 0 or > MaxRegexLength)
        {
            throw Invalid("invalid_regex", $"正则长度需在 1 到 {MaxRegexLength} 个字符之间。");
        }

        if (pattern.Contains("\\1", StringComparison.Ordinal)
            || pattern.Contains("\\2", StringComparison.Ordinal)
            || pattern.Contains("(?P=", StringComparison.Ordinal)
            || pattern.Contains("(?>", StringComparison.Ordinal))
        {
            throw Invalid("unsafe_regex", "正则包含回溯引用、原子组等高危构造，已拒绝。");
        }

        // 嵌套量词是 ReDoS 的典型来源，例如 (a+)+、(.*)*。
        if (Regex.IsMatch(pattern, @"\([^()]*[+*][^()]*\)\s*[+*{]"))
        {
            throw Invalid("unsafe_regex", "正则包含嵌套量词，可能造成灾难性回溯，已拒绝。");
        }

        try
        {
            _ = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }
        catch (ArgumentException)
        {
            throw Invalid("invalid_regex", $"正则 {pattern} 语法不合法。");
        }
    }

    public static void ValidateCidr(string value, string context)
    {
        if (System.Net.IPAddress.TryParse(value, out _))
        {
            return;
        }

        var parts = value.Split('/');
        if (parts.Length != 2
            || !System.Net.IPAddress.TryParse(parts[0], out var address)
            || !int.TryParse(parts[1], out var prefix)
            || prefix < 0
            || prefix > (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128))
        {
            throw Invalid("invalid_cidr", $"{context} 的网段 {value} 不合法。");
        }
    }

    private static void AddUri(JsonArray uris, string value)
    {
        if (uris.Any(x => string.Equals(x?.GetValue<string>(), value, StringComparison.Ordinal)))
        {
            return;
        }

        uris.Add(value);
    }

    private static string Single(IReadOnlyList<string> values, string context)
    {
        if (values.Count != 1)
        {
            throw Invalid("invalid_var_value", $"{context} 的该运算符只接受一个值。");
        }

        return values[0];
    }

    private static void ValidatePathValue(RoutePathSpec path)
    {
        var value = path.Value?.Trim() ?? string.Empty;

        if (value.Length is 0 or > 500 || value.Contains('?') || value.Contains('#'))
        {
            throw Invalid("invalid_path", "路径长度需在 1 到 500 个字符之间，且不含查询串或片段。");
        }

        if (path.Type is RoutePathTypes.Exact or RoutePathTypes.Prefix)
        {
            if (!value.StartsWith('/')
                || value.Any(char.IsWhiteSpace)
                || value.Contains('*')
                || value.Contains('$'))
            {
                throw Invalid("invalid_path", "exact/prefix 路径必须以 / 开头，且不含空白、* 与 $。");
            }

            path = path with { Value = value };
        }

        if (path.Type is RoutePathTypes.Regex or RoutePathTypes.Parameterized)
        {
            if (!value.StartsWith('/'))
            {
                throw Invalid("invalid_path", "regex/parameterized 路径必须以 / 开头。");
            }
        }
    }

    private static void EnsureName(string name, string label)
    {
        if (name.Length is 0 or > 128
            || !name.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.'))
        {
            throw Invalid("invalid_var_subject", $"{label}名称 {name} 不合法。");
        }
    }

    private static BusinessErrorException Invalid(string code, string message)
        => BusinessErrorException.Invalid(code, message);
}
