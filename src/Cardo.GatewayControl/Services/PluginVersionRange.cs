using NuGet.Versioning;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>APISIX 版本范围：统一保存为 NuGet 区间；兼容 “&gt;=3.17 &lt;4” 写法。</summary>
public static class PluginVersionRange
{
    public static string Normalize(string raw)
    {
        var value = raw.Trim();

        if (value.StartsWith("[", StringComparison.Ordinal) || value.StartsWith("(", StringComparison.Ordinal))
        {
            if (!VersionRange.TryParse(value, out var parsed))
            {
                throw BusinessErrorException.Invalid(
                    "plugin_pack_manifest_invalid",
                    "apisixVersionRange 不是合法的版本区间。");
            }

            return parsed.ToNormalizedString();
        }

        NuGetVersion? lower = null;
        var lowerInclusive = false;
        NuGetVersion? upper = null;
        var upperInclusive = false;

        foreach (var token in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var (op, versionText) = token.StartsWith(">=", StringComparison.Ordinal) ? (">=", token[2..])
                : token.StartsWith("<=", StringComparison.Ordinal) ? ("<=", token[2..])
                : token.StartsWith(">", StringComparison.Ordinal) ? (">", token[1..])
                : token.StartsWith("<", StringComparison.Ordinal) ? ("<", token[1..])
                : token.StartsWith("=", StringComparison.Ordinal) ? ("=", token[1..])
                : ("", token);

            if (!NuGetVersion.TryParse(versionText, out var version))
            {
                throw BusinessErrorException.Invalid(
                    "plugin_pack_manifest_invalid",
                    $"apisixVersionRange 中的版本 {versionText} 不合法。");
            }

            switch (op)
            {
                case ">=":
                    lower = version;
                    lowerInclusive = true;
                    break;
                case ">":
                    lower = version;
                    lowerInclusive = false;
                    break;
                case "<=":
                    upper = version;
                    upperInclusive = true;
                    break;
                case "<":
                    upper = version;
                    upperInclusive = false;
                    break;
                case "=":
                    lower = upper = version;
                    lowerInclusive = upperInclusive = true;
                    break;
                default:
                    // 裸版本视为精确匹配。
                    lower = upper = version;
                    lowerInclusive = upperInclusive = true;
                    break;
            }
        }

        var range = new VersionRange(
            lower,
            lowerInclusive,
            upper,
            upperInclusive);

        return range.ToNormalizedString();
    }

    public static bool Satisfies(string? rangeText, string? apisixVersion)
    {
        if (string.IsNullOrWhiteSpace(rangeText))
        {
            return true;
        }

        if (!NuGetVersion.TryParse(apisixVersion, out var version)
            || !VersionRange.TryParse(rangeText, out var range))
        {
            return false;
        }

        return range.Satisfies(version);
    }
}
