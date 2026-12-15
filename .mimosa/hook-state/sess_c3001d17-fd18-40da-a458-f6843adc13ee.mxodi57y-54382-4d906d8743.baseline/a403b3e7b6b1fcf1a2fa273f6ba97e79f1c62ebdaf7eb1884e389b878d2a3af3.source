namespace Cardo.Data.Entities;

public static class PluginInstallationOperations
{
    public const string Install = "install";
    public const string Uninstall = "uninstall";
    public const string Rollback = "rollback";
    public const string Verify = "verify";

    public static bool IsValid(string value) => value is Install or Uninstall or Rollback or Verify;
}

public static class PluginInstallationStatuses
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Installed = "installed";
    public const string Failed = "failed";
    public const string RollingBack = "rolling_back";
    public const string RolledBack = "rolled_back";
    public const string Removed = "removed";
    public const string Inconsistent = "inconsistent";

    public static bool IsActive(string value) => value is Pending or Running or RollingBack;
}

/// <summary>
/// 一次插件安装/升级/卸载/回滚/校验操作。历史行保留；当前安装状态由最新的成功
/// install 且之后没有成功 uninstall 推导。
/// </summary>
public sealed class GatewayPluginInstallation
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public string PluginName { get; set; } = string.Empty;

    public Guid PackId { get; set; }

    /// <summary>安装/回滚的目标版本；卸载/校验可为 null。</summary>
    public Guid? VersionId { get; set; }

    /// <summary>升级/回滚前的版本。</summary>
    public Guid? PreviousVersionId { get; set; }

    /// <summary>取值见 <see cref="PluginInstallationOperations"/>。</summary>
    public string Operation { get; set; } = PluginInstallationOperations.Install;

    /// <summary>取值见 <see cref="PluginInstallationStatuses"/>。</summary>
    public string Status { get; set; } = PluginInstallationStatuses.Pending;

    /// <summary>规划时冻结的目标实例 ID 列表（JSON 数组）。</summary>
    public string TargetInstanceIds { get; set; } = "[]";

    /// <summary>未参与扇出的实例及原因码（JSON 数组）。</summary>
    public string SkippedTargets { get; set; } = "[]";

    public Guid? RequestedBy { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public string? Error { get; set; }

    public string? Note { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public GatewayPluginPack? Pack { get; set; }

    public GatewayPluginPackVersion? Version { get; set; }

    public GatewayPluginPackVersion? PreviousVersion { get; set; }

    public List<GatewayPluginInstallationStep> Steps { get; set; } = [];
}

public static class PluginInstallationStepStatuses
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string Skipped = "skipped";

    public static bool IsValid(string value) => value is Pending or Running or Succeeded or Failed or Skipped;
}

/// <summary>安装操作在每个代理上的步骤留痕。</summary>
public sealed class GatewayPluginInstallationStep
{
    public Guid Id { get; set; }

    public Guid InstallationId { get; set; }

    public Guid? AgentId { get; set; }

    public Guid? InstanceId { get; set; }

    public Guid? CommandId { get; set; }

    /// <summary>stage / backup / install / reload / verify / rollback / uninstall。</summary>
    public string Stage { get; set; } = string.Empty;

    public string Status { get; set; } = PluginInstallationStepStatuses.Pending;

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>脱敏后的步骤详情 JSON。</summary>
    public string? Detail { get; set; }

    public string? Error { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public GatewayPluginInstallation? Installation { get; set; }

    public GatewayAgent? Agent { get; set; }
}
