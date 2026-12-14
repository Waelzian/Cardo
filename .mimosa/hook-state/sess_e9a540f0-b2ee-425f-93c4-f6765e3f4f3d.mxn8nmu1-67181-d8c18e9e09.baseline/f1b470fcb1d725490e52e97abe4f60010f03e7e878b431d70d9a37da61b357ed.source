namespace Cardo.Data.Entities;

/// <summary>IdP 自有设置。与平台设置同形但归属身份库，避免两个进程共享可写配置。</summary>
public sealed class IdpSetting
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }
}

/// <summary>身份与登录审计。结构与控制面审计一致，但写入 idp.audit_events。</summary>
public sealed class IdpAuditEvent
{
    public long Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public Guid? ActorId { get; set; }

    public string? ActorName { get; set; }

    /// <summary>actor_type：user / agent / system / api_key。</summary>
    public string ActorType { get; set; } = "user";

    public string Action { get; set; } = string.Empty;

    /// <summary>result：success / failure / denied。</summary>
    public string Result { get; set; } = "success";

    public string? TargetType { get; set; }

    public string? TargetId { get; set; }

    /// <summary>JSON 明细，便于按事件类型扩展字段。</summary>
    public string? Detail { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public string? RequestId { get; set; }

    public string? BeforeHash { get; set; }

    public string? AfterHash { get; set; }
}
