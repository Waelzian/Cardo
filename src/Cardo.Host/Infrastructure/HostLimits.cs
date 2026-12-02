using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Cardo.Host.Infrastructure;

/// <summary>
/// Kestrel 请求体、头部、超时与连接数上限。全部可用 Platform:Limits 覆盖，
/// 默认值按控制面板（含插件包上传）与本机环境取值。
/// </summary>
public static class HostLimits
{
    public static void Apply(KestrelServerOptions options, IConfiguration configuration)
    {
        var section = configuration.GetSection("Platform:Limits");

        var bodyMb = ReadLong(section, "MaxRequestBodySizeMb", 64);
        var headersKb = ReadLong(section, "MaxRequestHeadersTotalSizeKb", 32);
        var headerCount = ReadLong(section, "MaxRequestHeaderCount", 100);
        var headersTimeout = ReadLong(section, "RequestHeadersTimeoutSeconds", 30);
        var keepAlive = ReadLong(section, "KeepAliveTimeoutSeconds", 120);
        var maxConnections = ReadLong(section, "MaxConcurrentConnections", 0);
        var streamWindowKb = ReadLong(section, "Http2StreamWindowKb", 1024);
        var connectionWindowKb = ReadLong(section, "Http2ConnectionWindowKb", 16384);

        options.Limits.MaxRequestBodySize = bodyMb * 1024 * 1024;
        options.Limits.MaxRequestHeadersTotalSize = (int)(headersKb * 1024);
        options.Limits.MaxRequestHeaderCount = (int)headerCount;
        options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(headersTimeout);
        options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(keepAlive);
        options.Limits.MaxConcurrentConnections = maxConnections > 0 ? maxConnections : null;

        // 大文件分块走 HTTP/2 双向流：适度放大流/连接窗口，减少代理通道的等待往返。
        options.Limits.Http2.InitialStreamWindowSize = (int)(streamWindowKb * 1024);
        options.Limits.Http2.InitialConnectionWindowSize = (int)(connectionWindowKb * 1024);
        options.Limits.MinRequestBodyDataRate = new MinDataRate(
            bytesPerSecond: 240,
            gracePeriod: TimeSpan.FromSeconds(5));
    }

    private static long ReadLong(IConfiguration section, string key, long fallback)
        => long.TryParse(section[key], out var value) && value >= 0 ? value : fallback;
}
