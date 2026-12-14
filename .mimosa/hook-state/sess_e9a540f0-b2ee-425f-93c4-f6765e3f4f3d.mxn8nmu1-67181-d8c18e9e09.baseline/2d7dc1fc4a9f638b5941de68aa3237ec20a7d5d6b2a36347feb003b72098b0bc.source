namespace Cardo.Data.Entities;

public static class SnapshotSources
{
    public const string Publish = "publish";
    public const string Rollback = "rollback";
    public const string Acme = "acme";
    public const string CredentialSync = "credential_sync";

    public static bool IsValid(string value)
        => value is Publish or Rollback or Acme or CredentialSync;

    public static bool IsSystem(string value) => value is Acme or CredentialSync;
}

/// <summary>
/// 部署内的不可变配置快照。baseline 是管理状态全量副本，route_policies 是冻结的策略集合；
/// 发布与回滚都复用快照，发布期间继续编辑草稿不影响已冻结快照。
/// </summary>
public sealed class ConfigSnapshot
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>部署内单调递增。</summary>
    public long Version { get; set; }

    /// <summary>取值见 <see cref="SnapshotSources"/>。</summary>
    public string Source { get; set; } = SnapshotSources.Publish;

    /// <summary>规范化编译结果的 hash。</summary>
    public string Hash { get; set; } = string.Empty;

    /// <summary>管理状态全量副本（应用/路由/集群/目标）。</summary>
    public string Baseline { get; set; } = "{}";

    public string RoutePolicies { get; set; } = "[]";

    public int ResourceCount { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public ICollection<SnapshotResource> Resources { get; set; } = [];
}
