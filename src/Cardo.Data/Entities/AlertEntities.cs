namespace Cardo.Data.Entities;

public static class AlertComparators
{
    public const string GreaterThan = "gt";
    public const string GreaterOrEqual = "ge";
    public const string LessThan = "lt";
    public const string LessOrEqual = "le";

    public static bool IsValid(string value) => value is GreaterThan or GreaterOrEqual or LessThan or LessOrEqual;
}

public static class AlertScopes
{
    public const string All = "all";
    public const string Server = "server";
    public const string Tag = "tag";

    public static bool IsValid(string value) => value is All or Server or Tag;
}

public static class AlertStates
{
    public const string Firing = "firing";
    public const string Resolved = "resolved";
}

/// <summary>指标告警规则。作用范围为全部、单台服务器或标签。</summary>
public sealed class AlertRule
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public string Name { get; set; } = string.Empty;

    /// <summary>指标键，取值见 <c>AlertMetrics</c> 白名单。</summary>
    public string Metric { get; set; } = string.Empty;

    /// <summary>比较符，取值见 <see cref="AlertComparators"/>。</summary>
    public string Comparator { get; set; } = AlertComparators.GreaterThan;

    public double Threshold { get; set; }

    /// <summary>需要持续满足条件的秒数；0 表示当前一个采样桶。</summary>
    public int DurationSeconds { get; set; }

    /// <summary>取值见 <see cref="AlertScopes"/>。</summary>
    public string ScopeMode { get; set; } = AlertScopes.All;

    /// <summary>单台服务器 ID 或标签值；all 时为空。</summary>
    public string? ScopeValue { get; set; }

    public bool EmailEnabled { get; set; }

    /// <summary>逗号分隔的收件人。</summary>
    public string? EmailRecipients { get; set; }

    public bool WebhookEnabled { get; set; }

    public string? WebhookUrl { get; set; }

    /// <summary>持续触发时的再次通知间隔（分钟）；0 表示只通知首次。</summary>
    public int SilenceMinutes { get; set; } = 30;

    public bool Enabled { get; set; } = true;

    public Guid? CreatedByUserId { get; set; }

    public string? CreatedByName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>告警事件：同一规则与服务器同时最多一个未恢复事件。</summary>
public sealed class AlertEvent
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public Guid RuleId { get; set; }

    public Guid ServerId { get; set; }

    public string Metric { get; set; } = string.Empty;

    public string Comparator { get; set; } = string.Empty;

    public double Threshold { get; set; }

    public double ObservedValue { get; set; }

    /// <summary>取值见 <see cref="AlertStates"/>；resolved 事件保留历史。</summary>
    public string State { get; set; } = AlertStates.Firing;

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset LastEvaluatedAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public DateTimeOffset? LastNotifiedAt { get; set; }

    public string? NotifyError { get; set; }

    public AlertRule? Rule { get; set; }

    public ServerNode? Server { get; set; }
}
