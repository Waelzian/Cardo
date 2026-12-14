namespace Cardo.Data.Entities;

public static class StreamProfileStatuses
{
    public const string Draft = "draft";
    public const string Applying = "applying";
    public const string Applied = "applied";
    public const string Drift = "drift";
    public const string Failed = "failed";
    public const string Inconsistent = "inconsistent";

    public static bool IsValid(string value)
        => value is Draft or Applying or Applied or Drift or Failed or Inconsistent;
}

/// <summary>
/// 部署级四层监听档案：期望的 APISIX stream_proxy tcp/udp 条目。
/// 监听是进程配置，只能由代理写入 config.yaml；本表只存期望值与应用状态。
/// </summary>
public sealed class GatewayStreamProfile
{
    public Guid DeploymentId { get; set; }

    /// <summary>JSON 数组：[{protocol,port,tls,tlsPassthrough}]。</summary>
    public string Listeners { get; set; } = "[]";

    public int Revision { get; set; } = 1;

    /// <summary>取值见 <see cref="StreamProfileStatuses"/>。</summary>
    public string Status { get; set; } = StreamProfileStatuses.Draft;

    public int? AppliedRevision { get; set; }

    public string? AppliedHash { get; set; }

    public DateTimeOffset? AppliedAt { get; set; }

    public string? LastError { get; set; }

    public Guid? UpdatedBy { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}
