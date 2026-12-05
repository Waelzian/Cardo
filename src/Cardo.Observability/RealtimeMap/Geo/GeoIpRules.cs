using System.Net;
using System.Net.Sockets;

namespace Cardo.Observability.RealtimeMap.Geo;

/// <summary>GeoIP 的地址分类与展示文本规则；只做纯函数，便于单独审阅。</summary>
internal static class GeoIpRules
{
    public static bool IsPrivate(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.IsIPv6LinkLocal
            || address.IsIPv6SiteLocal
            || address.IsIPv6Multicast)
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var v6 = address.GetAddressBytes();
            return (v6[0] & 0xfe) == 0xfc; // fc00::/7 unique local
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] switch
        {
            0 or 10 or 127 => true,
            100 => bytes[1] is >= 64 and <= 127,
            169 => bytes[1] == 254,
            172 => bytes[1] is >= 16 and <= 31,
            192 => bytes[1] == 168,
            >= 224 => true,
            _ => false,
        };
    }

    public static string BuildChinaLabel(string? province, string? city, string? isp)
    {
        var location = string.Join(
            " · ",
            new[] { "中国", province, city }
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!.Trim()));

        return string.IsNullOrWhiteSpace(isp) ? location : $"{location} ({isp.Trim()})";
    }

    public static string BuildOverseasLabel(string? country, string? province, string? city)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(country))
        {
            parts.Add(country.Trim());
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            parts.Add(city.Trim());
        }
        else if (!string.IsNullOrWhiteSpace(province))
        {
            parts.Add(province.Trim());
        }

        return parts.Count == 0 ? "未知地区" : string.Join(" · ", parts);
    }
}
