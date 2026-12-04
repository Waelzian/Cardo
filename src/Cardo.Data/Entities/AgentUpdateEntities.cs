namespace Cardo.Data.Entities;

public static class AgentUpdateJobStatuses
{
    public const string Running = "running";
    public const string Paused = "paused";
    public const string Completed = "completed";
    public const string Failed = "failed";
}

public static class AgentUpdateTargetStatuses
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";

    /// <summary>平台/架构不匹配或已是目标版本；不计入失败，不暂停灰度。</summary>
    public const string Skipped = "skipped";
}

/// <summary>已签名的 Agent 发行包；文件本体落在配置的发行目录。</summary>
public sealed class AgentRelease
{
    public Guid Id { get; set; }

    public string Version { get; set; } = string.Empty;

    /// <summary>linux / windows。</summary>
    public string Platform { get; set; } = string.Empty;

    /// <summary>amd64 / arm64。</summary>
    public string Arch { get; set; } = string.Empty;

    public string Sha256 { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    /// <summary>ECDSA P-256 对规范化清单 JSON 的签名（base64，DER 编码）。</summary>
    public string Signature { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public Guid? CreatedByUserId { get; set; }

    public string? CreatedByName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>灰度更新任务：1 台 → 10% → 全量。</summary>
public sealed class AgentUpdateJob
{
    public Guid Id { get; set; }

    public Guid ReleaseId { get; set; }

    public string ScopeMode { get; set; } = "all";

    public string? ScopeValue { get; set; }

    /// <summary>取值见 <see cref="AgentUpdateJobStatuses"/>。</summary>
    public string Status { get; set; } = AgentUpdateJobStatuses.Running;

    /// <summary>当前批次：1 首次 1 台、2 约 10%、3 其余。</summary>
    public int Stage { get; set; } = 1;

    /// <summary>当前批次开始时间；用于「等待代理上线」超时，而不是任务创建时间。</summary>
    public DateTimeOffset StageStartedAt { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public string? CreatedByName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public AgentRelease? Release { get; set; }

    public ICollection<AgentUpdateTarget> Targets { get; set; } = [];
}

public sealed class AgentUpdateTarget
{
    public Guid Id { get; set; }

    public Guid JobId { get; set; }

    public Guid ServerId { get; set; }

    public int Stage { get; set; } = 1;

    /// <summary>取值见 <see cref="AgentUpdateTargetStatuses"/>。</summary>
    public string Status { get; set; } = AgentUpdateTargetStatuses.Pending;

    public string? Error { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public AgentUpdateJob? Job { get; set; }

    public ServerNode? Server { get; set; }
}
