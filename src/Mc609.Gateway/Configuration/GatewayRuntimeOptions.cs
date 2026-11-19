using System.Net;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// Gateway 配置节。监听地址与端口同时决定 Kestrel 端点、端口守卫与配置面状态。
/// 两个端点必须同时显式创建，见 docs/阶段4-方案.md 第 3.2 节。
/// </summary>
public sealed class GatewayRuntimeOptions
{
    public const string SectionName = "Gateway";

    public string ListenAddress { get; set; } = "localhost";

    public int ListenPort { get; set; } = 5081;

    public string Protocols { get; set; } = "Http1";

    /// <summary>默认值只写在 appsettings.json；这里保持空数组，避免环境变量覆盖时与代码默认值合并。</summary>
    public string[] AllowedSources { get; set; } = [];

    public int SnapshotPollIntervalSeconds { get; set; } = 10;

    public int SnapshotRetention { get; set; } = 50;

    public int ApplyTimeoutSeconds { get; set; } = 5;

    public bool StripPlatformCookies { get; set; } = true;

    public bool IsHttp2 => string.Equals(Protocols, "Http2", StringComparison.OrdinalIgnoreCase);

    public TimeSpan PollInterval => TimeSpan.FromSeconds(Math.Max(1, SnapshotPollIntervalSeconds));

    public TimeSpan ApplyTimeout => TimeSpan.FromSeconds(Math.Clamp(ApplyTimeoutSeconds, 1, 30));

    /// <summary>启动前调用；不合规直接抛出，避免带病监听。</summary>
    public void Validate(int platformPort)
    {
        if (ListenPort is 0 or < 1 or > 65535)
        {
            throw new InvalidOperationException("Gateway:ListenPort 必须在 1 到 65535 之间。");
        }

        if (ListenPort == platformPort)
        {
            throw new InvalidOperationException("Platform:ListenPort 与 Gateway:ListenPort 不能相同。");
        }

        if (!string.Equals(Protocols, "Http1", StringComparison.OrdinalIgnoreCase)
            && !IsHttp2)
        {
            throw new InvalidOperationException("Gateway:Protocols 只能是 Http1 或 Http2。");
        }

        if (string.IsNullOrWhiteSpace(ListenAddress))
        {
            throw new InvalidOperationException("Gateway:ListenAddress 不能为空。");
        }

        foreach (var source in AllowedSources)
        {
            if (!TryParseSource(source, out _))
            {
                throw new InvalidOperationException($"Gateway:AllowedSources 包含无效 CIDR：{source}。");
            }
        }

        if (SnapshotRetention < 1)
        {
            throw new InvalidOperationException("Gateway:SnapshotRetention 至少为 1。");
        }

        if (ApplyTimeoutSeconds is < 1 or > 30)
        {
            throw new InvalidOperationException("Gateway:ApplyTimeoutSeconds 必须在 1 到 30 之间。");
        }
    }

    public static bool TryParseSource(string value, out IPNetwork network)
        => IPNetwork.TryParse(value.Trim(), out network);

    /// <summary>IPv4-mapped IPv6 先还原，否则 127.0.0.1 与 ::ffff:127.0.0.1 会判成不同来源。</summary>
    public bool IsAllowedSource(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        foreach (var source in AllowedSources)
        {
            if (TryParseSource(source, out var network) && network.Contains(address))
            {
                return true;
            }
        }

        return false;
    }
}
