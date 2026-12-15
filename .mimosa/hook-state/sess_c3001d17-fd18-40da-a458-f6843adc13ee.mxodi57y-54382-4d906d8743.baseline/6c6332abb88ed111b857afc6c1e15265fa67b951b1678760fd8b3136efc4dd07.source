using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 结构化匹配条件与路径到 APISIX 表达式的编译。
/// paths 只有 exact/prefix 时直接写 uris；含 regex/parameterized 时整条路由用 uris=["/*"] + vars 的 uri 正则。
/// </summary>
public static class RouteExpression
{
    public const int MaxRegexLength = 512;

    private static readonly HashSet<string> Operators =
        new(StringComparer.Ordinal) { "==", "~=", "~~", "~*", "in", "has", "ipmatch" };

    private static readonly string[] AllowedMethods =
        ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS", "TRACE", "CONNECT"];

    public static bool IsAllowedMethod(string method)
        => AllowedMethods.Contains(method, StringComparer.Ordinal);

    /// <summary>把路径规格编译为 uris 与可选的 vars 路径条件。</summary>
    public static (JsonArray Uris, JsonArray? Vars, bool UsesRegex) CompilePaths(
        IReadOnlyList<RoutePathSpec> paths)
    {
        if (paths.Count == 0)
        {
            throw Invalid("invalid_path", "路由至少需要一个路径。");
        }

        var uris = new JsonArray();
        var patterns = new List<string>();
        var regexLike = paths.Any(x => RoutePathTypes.IsRegexLike(x.Type));

        foreach (var path in paths)
        {
            ValidatePathValue(path);

            switch (path.Type)
            {
                case RoutePathTypes.Exact:
                    uris.Add(path.Value);
                    patterns.Add("^" + Regex.Escape(path.Value) + "$");
                    break;
                case RoutePathTypes.Prefix:
                    var trimmed = path.Value.TrimEnd('/');

                    // 前缀同时匹配自身与子树；只写 /api/* 会让 /api 本身 404。
                    if (trimmed.Length == 0)
                    {
                        AddUri(uris, "/*");
                    }
                    else
                    {
                        AddUri(uris, trimmed);
                        AddUri(uris, trimmed + "/*");
                    }

                    patterns.Add(trimmed.Length == 0
                        ? "^/"
                        : "^" + Regex.Escape(trimmed) + "(?:/|$)");
                    break;
                case RoutePathTypes.Regex:
                    ValidateRegex(path.Value);
                    patterns.Add("(?:" + path.Value + ")");
                    break;
                case RoutePathTypes.Parameterized:
                    var parameterized = ToParameterizedRegex(path.Value);
                    ValidateRegex(parameterized);
                    patterns.Add(parameterized);
                    break;
                default:
                    throw Invalid("invalid_path_type", "路径类型只能是 exact、prefix、regex 或 parameterized。");
            }
        }

        if (!regexLike)
        {
            return (uris, null, false);
        }

        var vars = new JsonArray
        {
            new JsonArray("uri", "~~", string.Join('|', patterns)),
        };

        return (new JsonArray("/*"), vars, true);
    }

    /// <summary>把结构化条件编译为 lua-resty-expr 数组。</summary>
    public static JsonArray CompileConditions(
        IReadOnlyList<RouteConditionSpec> conditions,
        string context)
    {
        var result = new JsonArray();

        foreach (var condition in conditions)
        {
            var subject = MapSubject(condition.Subject);

            if (!Operators.Contains(condition.Operator))
            {
                throw Invalid("invalid_var_operator", $"{context} 的条件运算符 {condition.Operator} 不受支持。");
            }

            var values = condition.Values
                .Where(x => x is not null)
                .Select(x => x.Trim())
                .ToList();

            if (values.Count == 0)
            {
                throw Invalid("invalid_var_value", $"{context} 的条件值不能为空。");
            }

            switch (condition.Operator)
            {
                case "==":
                case "~=":
                case "has":
                    result.Add(new JsonArray(subject, condition.Operator, Single(values, context)));
                    break;
                case "~~":
                case "~*":
                    var pattern = Single(values, context);
                    ValidateRegex(pattern);
                    result.Add(new JsonArray(subject, condition.Operator, pattern));
                    break;
                case "in":
                case "ipmatch":
                    var array = new JsonArray();
                    foreach (var value in values)
                    {
                        if (condition.Operator == "ipmatch")
                        {
                            ValidateCidr(value, context);
                        }

                        array.Add(value);
                    }

                    result.Add(new JsonArray(subject, condition.Operator, array));
                    break;
            }
        }

        return result;
    }

    /// <summary>多个路由共用 /* 时，必须用 priority 唯一区分。</summary>
    public static bool RequiresUniquePriority(IReadOnlyList<RoutePathSpec> paths)
        => paths.Any(x => RoutePathTypes.IsRegexLike(x.Type));

    public static string MapSubject(string subject)
    {
        var value = subject?.Trim() ?? string.Empty;

        if (value is "uri" or "remote_addr")
        {
            return value;
        }

        if (value == "method")
        {
            return "request_method";
        }

        if (value.StartsWith("header:", StringComparison.OrdinalIgnoreCase))
        {
            var name = value["header:".Length..].Trim();
            EnsureName(name, "请求头");
            return "http_" + name.Replace('-', '_').ToLowerInvariant();
        }

        if (value.StartsWith("query:", StringComparison.OrdinalIgnoreCase))
        {
            var name = value["query:".Length..].Trim();
            EnsureName(name, "查询参数");
            return "arg_" + name;
        }

        if (value.StartsWith("cookie:", StringComparison.OrdinalIgnoreCase))
        {
            var name = value["cookie:".Length..].Trim();
            EnsureName(name, "Cookie");
            return "cookie_" + name;
        }

        throw Invalid(
            "invalid_var_subject",
            "条件字段只支持 header:名称、query:名称、cookie:名称、uri、remote_addr 与 method。");
    }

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
