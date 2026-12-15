using System.Text.Json.Serialization;

namespace Cardo.Apps.Infrastructure;

/// <summary>
/// 应用包 manifest v1。字段名按 camelCase 序列化；未知字段直接拒绝，避免拼写错误被静默忽略。
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppPackageManifest
{
    public string ApiVersion { get; set; } = "cardo.dev/v1";

    public string Kind { get; set; } = "Application";

    public AppManifestMetadata Metadata { get; set; } = new();

    public AppManifestSpec Spec { get; set; } = new();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestMetadata
{
    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? IconUrl { get; set; }

    /// <summary>系统应用：生命周期动作需要双人审批。</summary>
    public bool System { get; set; }

    public string? Vendor { get; set; }

    /// <summary>网关应用元数据；存在时部署收敛后自动进入 Gateway Registry。</summary>
    public AppManifestGateway? Gateway { get; set; }
}

/// <summary>网关应用如何把运行端口和密钥映射到 Gateway Registry。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestGateway
{
    public string AdminPort { get; set; } = "admin";

    public string DataPlanePort { get; set; } = "http";

    /// <summary>Prometheus 指标端口名；缺省时实例显示 metrics_not_configured，不猜 9091。</summary>
    public string? MetricsPort { get; set; }

    public string AdminKeyParameter { get; set; } = "adminKey";

    public string ViewerKeyParameter { get; set; } = "viewerKey";

    public string? RegionLabelParameter { get; set; } = "regionLabel";

    public string? LongitudeParameter { get; set; } = "longitude";

    public string? LatitudeParameter { get; set; } = "latitude";

    /// <summary>应用商店部署使用的运行时；当前只允许 container.docker。</summary>
    public AppManifestGatewayRuntime Runtime { get; set; } = new();

    /// <summary>网关代理模式：external / sidecar / none。</summary>
    public AppManifestGatewayAgent Agent { get; set; } = new();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestGatewayRuntime
{
    public string Kind { get; set; } = "container.docker";

    /// <summary>容器名后缀；实际名称为 cardo-app-&lt;shortId&gt;-&lt;resourceName&gt;。</summary>
    public string ResourceName { get; set; } = "apisix";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestGatewayAgent
{
    public string Mode { get; set; } = "external";
}
