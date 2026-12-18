namespace Cardo.Data.Entities;

public static class AlertChannelKinds
{
    public const string Feishu = "feishu";
    public const string DingTalk = "dingtalk";
    public const string WeCom = "wecom";
    public const string Slack = "slack";
    public const string Webhook = "webhook";

    public static bool IsValid(string? value)
        => value is Feishu or DingTalk or WeCom or Slack or Webhook;
}

public static class AlertChannelSeverities
{
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Critical = "critical";

    public static bool IsValid(string? value)
        => value is Info or Warning or Critical;

    public static int Rank(string? value) => value switch
    {
        Critical => 3,
        Warning => 2,
        _ => 1,
    };
}

/// <summary>平台告警多渠道通知目标（飞书、钉钉、企业微信、Slack、签名 Webhook）。</summary>
public sealed class AlertNotificationChannel
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public string Name { get; set; } = string.Empty;

    /// <summary>渠道类型，取值见 <see cref="AlertChannelKinds"/>。</summary>
    public string Kind { get; set; } = AlertChannelKinds.Webhook;

    public bool Enabled { get; set; } = true;

    /// <summary>最低触发级别，取值见 <see cref="AlertChannelSeverities"/>。</summary>
    public string MinSeverity { get; set; } = AlertChannelSeverities.Warning;

    public bool NotifyOnResolved { get; set; } = true;

    public string EncryptedUrl { get; set; } = string.Empty;

    public string UrlHint { get; set; } = string.Empty;

    public string? EncryptedSecret { get; set; }

    public DateTimeOffset? LastTestedAt { get; set; }

    public bool? LastTestOk { get; set; }

    public string? LastTestError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
