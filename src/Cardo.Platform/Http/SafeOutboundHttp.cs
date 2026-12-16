using System.Net;
using System.Net.Sockets;

namespace Cardo.Platform.Http;

/// <summary>
/// 服务端主动请求外部 URL 的地址校验：只允许 http/https，拒绝 localhost、环回、
/// 私有、链路本地、保留、组播与文档网段，发送前解析域名并检查全部结果。
/// </summary>
public static class SafeOutboundHttp
{
    public static bool IsLiteralAllowed(Uri? uri)
    {
        if (uri is null || !IsHttpScheme(uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            return false;
        }

        if (IsLocalHostName(uri.DnsSafeHost))
        {
            return false;
        }

        return !IPAddress.TryParse(uri.DnsSafeHost, out var address) || IsAllowedAddress(address);
    }

    public static async Task EnsureAllowedAsync(Uri uri, CancellationToken cancellationToken)
    {
        if (!IsHttpScheme(uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            throw new InvalidOperationException("URL 必须是 http/https 且包含主机名。");
        }

        if (IsLocalHostName(uri.DnsSafeHost))
        {
            throw new InvalidOperationException("目标地址不允许访问 localhost 或保留地址。");
        }

        if (IPAddress.TryParse(uri.DnsSafeHost, out var literal))
        {
            if (!IsAllowedAddress(literal))
            {
                throw new InvalidOperationException("目标地址不允许访问 localhost、环回、私有或保留地址。");
            }

            return;
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, cancellationToken);
        }
        catch (SocketException ex)
        {
            throw new InvalidOperationException($"目标域名解析失败：{ex.Message}");
        }

        if (addresses.Length == 0 || addresses.Any(address => !IsAllowedAddress(address)))
        {
            throw new InvalidOperationException("目标地址不允许访问 localhost、环回、私有或保留地址。");
        }
    }

    private static bool IsHttpScheme(Uri uri)
        => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;

    private static bool IsLocalHostName(string host)
    {
        var normalized = host.Trim().TrimEnd('.').ToLowerInvariant();
        return normalized == "localhost" || normalized.EndsWith(".localhost", StringComparison.Ordinal);
    }

    private static bool IsAllowedAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.Broadcast)
            || address.Equals(IPAddress.None)
            || address.IsIPv6Multicast
            || address.IsIPv6LinkLocal
            || address.IsIPv6SiteLocal)
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            if (b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224)
            {
                return false;
            }

            if (b[0] == 100 && (b[1] & 0xC0) == 64)
            {
                return false; // 100.64.0.0/10
            }

            if (b[0] == 169 && b[1] == 254)
            {
                return false; // 169.254.0.0/16
            }

            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            {
                return false; // 172.16.0.0/12
            }

            if (b[0] == 192 && b[1] == 168)
            {
                return false; // 192.168.0.0/16
            }

            if (b[0] == 192 && b[1] == 0 && b[2] == 0)
            {
                return false; // 192.0.0.0/24
            }

            if (b[0] == 192 && b[1] == 0 && b[2] == 2)
            {
                return false; // 192.0.2.0/24
            }

            if (b[0] == 198 && (b[1] & 0xFE) == 18)
            {
                return false; // 198.18.0.0/15
            }

            if (b[0] == 198 && b[1] == 51 && b[2] == 100)
            {
                return false; // 198.51.100.0/24
            }

            if (b[0] == 203 && b[1] == 0 && b[2] == 113)
            {
                return false; // 203.0.113.0/24
            }

            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            if ((b[0] & 0xFE) == 0xFC)
            {
                return false; // fc00::/7 唯一本地地址
            }

            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8)
            {
                return false; // 2001:db8::/32 文档地址
            }

            return true;
        }

        return false;
    }
}
