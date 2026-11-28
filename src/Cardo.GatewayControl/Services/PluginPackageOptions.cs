namespace Cardo.GatewayControl.Services;

/// <summary>插件包上传/签名/审批策略；绑定 Gateway:PluginPackages。</summary>
public sealed class PluginPackageOptions
{
    public const string SectionName = "Gateway:PluginPackages";

    public long MaxArchiveBytes { get; set; } = 10 * 1024 * 1024;

    public long MaxUncompressedBytes { get; set; } = 50 * 1024 * 1024;

    public int MaxFiles { get; set; } = 200;

    public int MaxManifestBytes { get; set; } = 256 * 1024;

    public int MaxPathLength { get; set; } = 200;

    public bool RequireSignature { get; set; }

    /// <summary>上传人与审批人必须不同；Development 可关闭。</summary>
    public bool RequireDualApproval { get; set; }
}
