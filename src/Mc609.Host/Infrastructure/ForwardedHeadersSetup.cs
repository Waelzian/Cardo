using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

namespace Mc609.Host.Infrastructure;

/// <summary>
/// 反向代理信任边界。只有配置中列出的代理地址或网段才能注入
/// X-Forwarded-For / X-Forwarded-Proto；默认只信任回环，避免直连请求伪造客户端 IP。
/// 阶段 4 部署 Caddy 时通过 ReverseProxy:KnownProxies/KnownIPNetworks 加入其地址。
/// </summary>
public static class ForwardedHeadersSetup
{
    private const string SectionName = "ReverseProxy";

    public static WebApplicationBuilder AddMc609ForwardedHeaders(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            var forwardLimit = builder.Configuration.GetValue<int?>($"{SectionName}:ForwardLimit") ?? 1;
            if (forwardLimit < 1)
            {
                throw new InvalidOperationException("ReverseProxy:ForwardLimit 必须大于 0。");
            }

            options.ForwardLimit = forwardLimit;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();

            foreach (var proxy in ReadList(builder.Configuration, "KnownProxies"))
            {
                if (!IPAddress.TryParse(proxy, out var address))
                {
                    throw new InvalidOperationException($"ReverseProxy:KnownProxies 包含无效 IP：{proxy}");
                }

                options.KnownProxies.Add(address);
            }

            foreach (var network in ReadList(builder.Configuration, "KnownIPNetworks"))
            {
                if (!System.Net.IPNetwork.TryParse(network, out var parsed))
                {
                    throw new InvalidOperationException($"ReverseProxy:KnownIPNetworks 包含无效 CIDR：{network}");
                }

                options.KnownIPNetworks.Add(parsed);
            }
        });

        return builder;
    }

    private static IReadOnlyList<string> ReadList(IConfiguration configuration, string key)
        => configuration.GetSection($"{SectionName}:{key}").Get<string[]>()
           ?? [];
}