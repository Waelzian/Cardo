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
public static partial class RouteExpression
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
}
