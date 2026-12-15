namespace Cardo.GatewayControl.Infrastructure;

/// <summary>端点 URL 的唯一拼装/规范化实现；存储仍是 scheme/host/port/path 四段。</summary>
public static class GatewayEndpointUrl
{
    public static string Build(string scheme, string host, int port, string? path)
    {
        var builder = new UriBuilder(scheme, host, port)
        {
            Path = NormalizePath(path),
        };

        return builder.Uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    public static string NormalizePath(string? path)
        => string.IsNullOrWhiteSpace(path)
            ? "/"
            : path.StartsWith('/') ? path : "/" + path;

    /// <summary>回环主机（localhost / 127.0.0.1 / ::1）。</summary>
    public static bool IsLoopbackHost(string host)
    {
        var value = host.Trim().Trim('[', ']');
        return string.Equals(value, "localhost", StringComparison.OrdinalIgnoreCase)
               || System.Net.IPAddress.TryParse(value, out var ip) && System.Net.IPAddress.IsLoopback(ip);
    }
}
