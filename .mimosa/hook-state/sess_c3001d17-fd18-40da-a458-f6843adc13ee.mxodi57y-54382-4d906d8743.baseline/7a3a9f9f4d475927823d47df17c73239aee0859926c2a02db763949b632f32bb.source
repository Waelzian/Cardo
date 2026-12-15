using System.Net;
using System.Net.Sockets;

namespace Cardo.Shared;

/// <summary>回环与私网判断：用于限定初始化诊断与邮件测试等匿名入口。</summary>
public static class NetworkAddresses
{
    public static bool IsPrivateOrLoopback(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal
                   || address.IsIPv6SiteLocal
                   || address.IsIPv6UniqueLocal;
        }

        var bytes = address.GetAddressBytes();

        return bytes[0] == 127
               || bytes[0] == 10
               || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
               || (bytes[0] == 192 && bytes[1] == 168)
               || (bytes[0] == 169 && bytes[1] == 254);
    }

    /// <summary>主机名解析出的所有地址都必须是回环或私网；解析失败按不允许处理。</summary>
    public static async Task<bool> IsPrivateOrLoopbackHostAsync(
        string host,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        if (IPAddress.TryParse(host.Trim('[', ']'), out var ip))
        {
            return IsPrivateOrLoopback(ip);
        }

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            return addresses.Length > 0 && addresses.All(IsPrivateOrLoopback);
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
