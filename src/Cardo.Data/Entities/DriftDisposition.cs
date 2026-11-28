namespace Cardo.Data.Entities;

public static class DriftDispositionActions
{
    public const string Accept = "accept";
    public const string Ignore = "ignore";

    public static bool IsValid(string value) => value is Accept or Ignore;
}

/// <summary>
/// 漂移逐项处置：按观测哈希抑制同一资源项。观测哈希变化后处置自动失效，
/// 避免永久掩盖真实篡改。接受无到期时间；忽略必须有到期时间。
/// </summary>
public sealed class DriftDisposition
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="DriftItemTypes"/>。</summary>
    public string ItemType { get; set; } = string.Empty;

    public string ObservedHash { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="DriftDispositionActions"/>。</summary>
    public string Action { get; set; } = DriftDispositionActions.Accept;

    public string? Note { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public string? CreatedByName { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? RevokedBy { get; set; }
}
