namespace Cardo.Apps.Infrastructure;

/// <summary>应用商店配置。镜像允许列表按规范化后的 repository 前缀匹配。</summary>
public sealed class AppStoreOptions
{
    public const string SectionName = "AppStore";

    /// <summary>
    /// 允许的镜像仓库前缀，例如 docker.io、quay.io、ghcr.io、docker.io/cardo。
    /// 空列表表示拒绝所有镜像（不是放开）。
    /// </summary>
    public string[] AllowedRegistries { get; set; } =
        ["docker.io", "quay.io", "ghcr.io", "mcr.microsoft.com"];

    public int MaxContainersPerPackage { get; set; } = 8;

    public int MaxFilesPerContainer { get; set; } = 20;

    public int MaxFileBytes { get; set; } = 256 * 1024;

    public int MaxTotalFileBytes { get; set; } = 2 * 1024 * 1024;

    public int MaxManifestBytes { get; set; } = 256 * 1024;

    /// <summary>原生程序制品目录；相对路径按进程当前目录解析。</summary>
    public string ArtifactsPath { get; set; } = "app-artifacts";

    /// <summary>单个制品大小上限，默认 512MiB。</summary>
    public long MaxArtifactBytes { get; set; } = 512L * 1024 * 1024;

    /// <summary>系统应用生命周期审批有效期。</summary>
    public int ApprovalExpiryHours { get; set; } = 24;

    /// <summary>单次部署操作超时；超时后由后台标记失败。</summary>
    public int OperationTimeoutMinutes { get; set; } = 60;

    /// <summary>
    /// 代理侧单次计划执行的硬上限（见 agent appdeploy_session.go）。
    /// 控制面下发与超时判定都必须使用同一上限，避免代理提前中止而服务端仍在等待。
    /// </summary>
    public const int MaxOperationTimeoutMinutes = 60;

    public int EffectiveOperationTimeoutMinutes
        => Math.Clamp(OperationTimeoutMinutes, 1, MaxOperationTimeoutMinutes);

    public string[] NormalizedRegistries()
        => AllowedRegistries
            .Select(x => x.Trim().TrimEnd('/').ToLowerInvariant())
            .Where(x => x.Length > 0)
            .ToArray();
}
