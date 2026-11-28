namespace Cardo.Data.Entities;

/// <summary>
/// 部署的 Admin/Viewer 两把 key 的加密存储。API 只回显指纹与更新时间，
/// 明文仅在写入时出现在进程内，不落库、不写日志与审计。
/// </summary>
public sealed class DeploymentCredential
{
    public Guid DeploymentId { get; set; }

    public string AdminKeyCiphertext { get; set; } = string.Empty;

    public string ViewerKeyCiphertext { get; set; } = string.Empty;

    /// <summary>SHA-256 前 8 字节的十六进制，用于界面识别与轮换确认。</summary>
    public string AdminKeyFingerprint { get; set; } = string.Empty;

    public string ViewerKeyFingerprint { get; set; } = string.Empty;

    /// <summary>上一版指纹；用于轮换确认与界面提示，不保存旧明文。</summary>
    public string? PreviousAdminKeyFingerprint { get; set; }

    public string? PreviousViewerKeyFingerprint { get; set; }

    /// <summary>最近一次轮换时间；创建时为 null。</summary>
    public DateTimeOffset? RotatedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}
