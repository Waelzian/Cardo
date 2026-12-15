using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Builder;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Cardo.Platform.Http;

/// <summary>
/// 反向代理信任边界。
/// <c>ReverseProxy:Mode = none</c>（默认）完全不处理转发头，客户端无法伪造来源 IP；
/// <c>trusted</c> 只信任显式列出的代理地址或网段，列表为空时启动失败。
/// </summary>
public static class ForwardedHeadersSetup
{
    private const string SectionName = "ReverseProxy";

    /// <summary>返回是否启用转发头中间件。</summary>
    public static bool AddCardoForwardedHeaders(this WebApplicationBuilder builder)
    {
        var mode = builder.Configuration[$"{SectionName}:Mode"] ?? "none";

        if (string.Equals(mode, "none", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(mode, "trusted", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"ReverseProxy:Mode 只能是 none 或 trusted，当前为“{mode}”。");
        }

        var proxies = ReadList(builder.Configuration, "KnownProxies");
        var networks = ReadList(builder.Configuration, "KnownIPNetworks");
        if (proxies.Count == 0 && networks.Count == 0)
        {
            throw new InvalidOperationException(
                "ReverseProxy:Mode=trusted 时必须配置 KnownProxies 或 KnownIPNetworks，"
                + "拒绝信任任意来源的转发头。");
        }

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            var forwardLimit = builder.Configuration.GetValue<int?>($"{SectionName}:ForwardLimit") ?? 1;
            if (forwardLimit < 1)
            {
                throw new InvalidOperationException("ReverseProxy:ForwardLimit 必须大于 0。");
            }

            options.ForwardLimit = forwardLimit;

            // 清掉框架默认值后只写入显式配置项，避免“空列表=信任所有”。
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();

            foreach (var proxy in proxies)
            {
                if (!IPAddress.TryParse(proxy, out var address))
                {
                    throw new InvalidOperationException($"ReverseProxy:KnownProxies 包含无效 IP：{proxy}");
                }

                options.KnownProxies.Add(address);
            }

            foreach (var network in networks)
            {
                if (!System.Net.IPNetwork.TryParse(network, out var parsed))
                {
                    throw new InvalidOperationException($"ReverseProxy:KnownIPNetworks 包含无效 CIDR：{network}");
                }

                options.KnownIPNetworks.Add(parsed);
            }
        });

        return true;
    }

    private static IReadOnlyList<string> ReadList(IConfiguration configuration, string key)
        => configuration.GetSection($"{SectionName}:{key}").Get<string[]>() ?? [];
}
