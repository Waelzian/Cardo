namespace Cardo.Data.Entities;

public static class AppDeploymentStatuses
{
    public const string PendingApproval = "pending_approval";
    public const string Deploying = "deploying";
    public const string Running = "running";
    public const string Stopped = "stopped";
    public const string Failed = "failed";
    public const string Removing = "removing";
    public const string Removed = "removed";

    public static readonly IReadOnlyList<string> Active =
        [PendingApproval, Deploying, Running, Stopped, Failed, Removing];

    public static bool IsValid(string value)
        => value is PendingApproval or Deploying or Running or Stopped or Failed or Removing or Removed;
}

public static class AppDeploymentHealths
{
    public const string Unknown = "unknown";
    public const string Healthy = "healthy";
    public const string Degraded = "degraded";
    public const string Offline = "offline";
}

public static class AppPlacementModes
{
    public const string Node = "node";
    public const string Labels = "labels";

    public static bool IsValid(string value) => value is Node or Labels;
}

public static class AppOperationActions
{
    public const string Install = "install";
    public const string Upgrade = "upgrade";
    public const string Reconfigure = "reconfigure";
    public const string Rollback = "rollback";
    public const string Start = "start";
    public const string Stop = "stop";
    public const string Restart = "restart";
    public const string Remove = "remove";
    public const string Check = "check";

    public static bool IsValid(string value)
        => value is Install or Upgrade or Reconfigure or Rollback or Start or Stop or Restart
            or Remove or Check;

    /// <summary>会改变容器/卷或需要下发计划的动作。</summary>
    public static bool IsLifecycle(string value)
        => value is Install or Upgrade or Reconfigure or Rollback or Start or Stop or Restart or Remove;
}

public static class AppOperationStatuses
{
    public const string PendingApproval = "pending_approval";
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string Rejected = "rejected";

    public static readonly IReadOnlyList<string> Active = [PendingApproval, Queued, Running];

    public static bool IsValid(string value)
        => value is PendingApproval or Queued or Running or Succeeded or Failed or Rejected;
}

/// <summary>
/// 一个应用在单台 Node 上的期望状态。目标 revision 是期望值，已应用 revision 是最后一次成功执行的值；
/// 健康与最近检查结果由 Agent 读回更新。
/// </summary>
public sealed class AppDeployment
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public string Name { get; set; } = string.Empty;

    public Guid PackageId { get; set; }

    public Guid NodeId { get; set; }

    /// <summary>取值见 <see cref="AppPlacementModes"/>；节点在创建时解析并固定。</summary>
    public string PlacementMode { get; set; } = AppPlacementModes.Node;

    /// <summary>运行时资源名短标识；新部署使用随机后缀，存量部署保留建库时值。</summary>
    public string RuntimeKey { get; set; } = string.Empty;

    /// <summary>标签放置时使用的标签 JSON 数组。</summary>
    public string PlacementTags { get; set; } = "[]";

    public Guid? TargetRevisionId { get; set; }

    public Guid? AppliedRevisionId { get; set; }

    /// <summary>取值见 <see cref="AppDeploymentStatuses"/>。</summary>
    public string Status { get; set; } = AppDeploymentStatuses.PendingApproval;

    /// <summary>取值见 <see cref="AppDeploymentHealths"/>。</summary>
    public string Health { get; set; } = AppDeploymentHealths.Unknown;

    public DateTimeOffset? LastCheckedAt { get; set; }

    public string? LastCheckJson { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public string? CreatedByName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public AppPackage? Package { get; set; }

    public ServerNode? Node { get; set; }
}

/// <summary>
/// 不可变部署修订。PlanTemplateJson 只含 <c>${param:key}</c> 占位；敏感值单独加密。
/// 回滚复制历史修订的配置与密钥，保证升降级可复现。
/// </summary>
public sealed class AppDeploymentRevision
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>部署内从 1 递增。</summary>
    public int Number { get; set; }

    public Guid PackageVersionId { get; set; }

    public string PlanTemplateJson { get; set; } = "{}";

    /// <summary>非敏感参数值 JSON 对象。</summary>
    public string ConfigJson { get; set; } = "{}";

    /// <summary>敏感参数值 JSON 的 Data Protection 密文。</summary>
    public string SecretsCiphertext { get; set; } = string.Empty;

    public string ContentHash { get; set; } = string.Empty;

    /// <summary>install / upgrade / reconfigure / rollback。</summary>
    public string Reason { get; set; } = AppOperationActions.Install;

    public Guid? SourceRevisionId { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public string? CreatedByName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public AppDeployment? Deployment { get; set; }

    public AppPackageVersion? PackageVersion { get; set; }
}

/// <summary>
/// 部署生命周期操作。系统应用先进入 pending_approval，由不同用户批准后排队；
/// 同一部署同时只允许一个活动操作（部分唯一索引兜底）。
/// </summary>
public sealed class AppDeploymentOperation
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public Guid? RevisionId { get; set; }

    /// <summary>取值见 <see cref="AppOperationActions"/>。</summary>
    public string Action { get; set; } = AppOperationActions.Install;

    /// <summary>取值见 <see cref="AppOperationStatuses"/>。</summary>
    public string Status { get; set; } = AppOperationStatuses.Queued;

    public Guid? RequestedByUserId { get; set; }

    public string? RequestedByName { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public string? ApprovedByName { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>卸载操作是否同时删除命名卷/进程持久化目录。</summary>
    public bool PurgeVolumes { get; set; }

    public string? Error { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public AppDeployment? Deployment { get; set; }
}

/// <summary>操作步骤留痕；不记录 env、文件内容或密钥。</summary>
public sealed class AppDeploymentStep
{
    public Guid Id { get; set; }

    public Guid OperationId { get; set; }

    public int Sequence { get; set; }

    public string Phase { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string? Message { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>节点 host 端口占用。唯一索引保证同一节点同一协议端口只能被一个部署占用。</summary>
public sealed class AppDeploymentPort
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public Guid NodeId { get; set; }

    public string Protocol { get; set; } = "tcp";

    public int HostPort { get; set; }

    public string ContainerName { get; set; } = string.Empty;

    public string PortName { get; set; } = string.Empty;

    public int ContainerPort { get; set; }
}
