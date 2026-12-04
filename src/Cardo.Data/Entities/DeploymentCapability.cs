namespace Cardo.Data.Entities;

/// <summary>
/// 部署级能力档案：最近一次成功探测得到的 APISIX 版本、插件清单、stream/Control API
/// 支持与 schema 差异警告。升级检查用它对比实时探测；不替代发布前预检。
/// </summary>
public sealed class DeploymentCapability
{
    public Guid DeploymentId { get; set; }

    public string? ApisixVersion { get; set; }

    /// <summary>最近一次成功探测的 HTTP 插件清单是否包含 cardo-auth；null 表示未探测。</summary>
    public bool? CardoAuthPresent { get; set; }

    /// <summary>HTTP 插件名数组（JSON）。</summary>
    public string HttpPlugins { get; set; } = "[]";

    /// <summary>stream 插件名数组（JSON）。</summary>
    public string StreamPlugins { get; set; } = "[]";

    public int HttpPluginCount { get; set; }

    public int StreamPluginCount { get; set; }

    public bool? StreamSupported { get; set; }

    /// <summary>APISIX Control API 是否可用；探测失败或未启用时为 null。</summary>
    public bool? ControlApiSupported { get; set; }

    public string? CatalogHash { get; set; }

    /// <summary>版本与差异警告数组（JSON）。</summary>
    public string Warnings { get; set; } = "[]";

    public DateTimeOffset ProbedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
