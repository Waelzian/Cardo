namespace Cardo.Data.Entities;

public static class AgentCommandKinds
{
    public const string PluginInstall = "plugin.install";
    public const string PluginUninstall = "plugin.uninstall";
    public const string PluginRollback = "plugin.rollback";
    public const string PluginVerify = "plugin.verify";
    public const string PluginReload = "plugin.reload";
    public const string StreamApplyProfile = "stream.applyProfile";
    public const string StreamVerify = "stream.verify";
    public const string Status = "status";

    public static bool IsValid(string value) => value is PluginInstall or PluginUninstall
        or PluginRollback or PluginVerify or PluginReload or StreamApplyProfile or StreamVerify
        or Status;
}

public static class AgentCommandStatuses
{
    public const string Queued = "queued";
    public const string Claimed = "claimed";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string TimedOut = "timed_out";
    public const string Canceled = "canceled";

    public static bool IsTerminal(string value) => value is Succeeded or Failed or TimedOut or Canceled;
}

/// <summary>
/// 面板下发给代理的白名单命令。代理长轮询领取并回报结果；
/// installation_id 为空时用于四层监听或独立校验。
/// </summary>
public sealed class GatewayAgentCommand
{
    public Guid Id { get; set; }

    public Guid AgentId { get; set; }

    public Guid DeploymentId { get; set; }

    public Guid? InstallationId { get; set; }

    /// <summary>命令目标实例；旧数据为空时按代理绑定关系回填。</summary>
    public Guid? InstanceId { get; set; }

    /// <summary>取值见 <see cref="AgentCommandKinds"/>。</summary>
    public string Kind { get; set; } = string.Empty;

    public string Payload { get; set; } = "{}";

    /// <summary>取值见 <see cref="AgentCommandStatuses"/>。</summary>
    public string Status { get; set; } = AgentCommandStatuses.Queued;

    public DateTimeOffset? LeaseUntil { get; set; }

    public int Attempts { get; set; }

    public string? Result { get; set; }

    public string? Error { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ClaimedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public GatewayAgent? Agent { get; set; }

    public GatewayInstance? Instance { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public GatewayPluginInstallation? Installation { get; set; }
}
