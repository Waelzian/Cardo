using Cardo.Shared;

namespace Cardo.Data.Entities;

/// <summary>逻辑隔离项目；默认内置 default 项目承接存量与单人自托管资源。</summary>
public sealed class Project
{
    public Guid Id { get; set; }

    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsDefault { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public ICollection<WorkspaceEnvironment> Environments { get; set; } = [];
}

/// <summary>项目下的运行时环境空间（development / staging / production）。</summary>
public sealed class WorkspaceEnvironment
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Tier { get; set; } = EnvironmentTiers.Development;

    public string? Description { get; set; }

    public bool IsDefault { get; set; }

    public bool RequireApprovalForDeploy { get; set; }

    public bool RequireMfaForRelease { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public Project? Project { get; set; }

    public ICollection<EnvironmentMembership> Memberships { get; set; } = [];
}

/// <summary>控制面环境成员授权：把 IdP 用户绑定到指定环境的 admin / operator / viewer 角色。</summary>
public sealed class EnvironmentMembership
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; }

    public Guid UserId { get; set; }

    public string Role { get; set; } = EnvironmentRoles.Viewer;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public WorkspaceEnvironment? Environment { get; set; }
}
