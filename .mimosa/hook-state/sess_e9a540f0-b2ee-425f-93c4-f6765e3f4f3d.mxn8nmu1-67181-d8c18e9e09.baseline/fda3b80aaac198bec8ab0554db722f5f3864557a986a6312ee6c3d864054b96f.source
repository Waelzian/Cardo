using System.Text.RegularExpressions;

namespace Cardo.Observability.RealtimeMap.Geo;

public sealed record Ip2RegionRecord(string Country, string? Province, string? City, string? Isp);

/// <summary>
/// ip2region 返回文本解析：兼容 v2 <c>中国|0|广东省|深圳市|电信</c>
/// 与 v3 <c>中国|广东省|深圳市|电信|CN</c>。
/// </summary>
public static partial class Ip2RegionParser
{
    public static Ip2RegionRecord? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var parts = raw.Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return null;
        }

        var country = Clean(parts[0]) ?? string.Empty;
        string? province;
        string? city;
        string? isp;

        if (parts.Length >= 5 && parts[1] != "0" && IsoCode().IsMatch(parts[4]))
        {
            // v3: country|province|city|isp|iso-alpha2
            province = Clean(parts[1]);
            city = Clean(parts[2]);
            isp = Clean(parts[3]);
        }
        else if (parts.Length >= 5)
        {
            // v2: country|region|province|city|isp；region 通常是 0。
            province = Clean(parts[2]);
            city = Clean(parts[3]);
            isp = Clean(parts[4]);
        }
        else
        {
            province = parts.Length > 1 ? Clean(parts[1]) : null;
            city = parts.Length > 2 ? Clean(parts[2]) : null;
            isp = parts.Length > 3 ? Clean(parts[3]) : null;
        }

        if (string.IsNullOrEmpty(country) && province is null && city is null)
        {
            return null;
        }

        return new Ip2RegionRecord(country, province, city, isp);
    }

    private static string? Clean(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) || text == "0" ? null : text;
    }

    [GeneratedRegex("^[A-Za-z]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex IsoCode();
}
