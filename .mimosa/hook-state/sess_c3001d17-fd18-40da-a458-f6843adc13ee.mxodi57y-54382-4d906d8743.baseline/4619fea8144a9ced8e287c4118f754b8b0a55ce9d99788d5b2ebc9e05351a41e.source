using System.Net;
using System.Net.Sockets;

namespace Cardo.ServerControl.Infrastructure;

/// <summary>
/// 告警 webhook 的目标校验：拒绝环回、链路本地（云元数据）、未指定与组播地址。
/// 私网地址允许（常见内网 webhook 场景），但绝不连接本机与云元数据端点。
/// </summary>
public static class WebhookTargetPolicy
{
    public static bool IsLiteralAllowed(Uri uri)
        => !IPAddress.TryParse(uri.DnsSafeHost, out var address) || IsAllowed(address);

    /// <summary>发送前解析域名，任一解析结果落在禁止网段即拒绝，缓解 DNS 指向内网/本机。</summary>
    public static async Task EnsureAllowedAsync(Uri uri, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(uri.DnsSafeHost, out var literal))
        {
            if (!IsAllowed(literal))
            {
                throw new InvalidOperationException("Webhook 目标地址不允许访问本机或链路本地地址。");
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
            throw new InvalidOperationException($"Webhook 域名解析失败：{ex.Message}");
        }

        if (addresses.Length == 0 || addresses.Any(address => !IsAllowed(address)))
        {
            throw new InvalidOperationException("Webhook 目标地址不允许访问本机或链路本地地址。");
        }
    }

    private static bool IsAllowed(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] != 169 || bytes[1] != 254; // 169.254.0.0/16
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return !address.IsIPv6LinkLocal && !address.IsIPv6Multicast;
        }

        return true;
    }
}
