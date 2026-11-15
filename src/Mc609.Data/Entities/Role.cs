namespace Mc609.Data.Entities;

/// <summary>平台角色。内置角色不可删除、不可改权限；自定义角色可分配任意已知权限。</summary>
public sealed class Role
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string NormalizedName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsBuiltin { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<RolePermission> Permissions { get; set; } = [];

    public ICollection<RoleAssignment> Assignments { get; set; } = [];
}

public sealed class RolePermission
{
    public Guid RoleId { get; set; }

    public string Permission { get; set; } = string.Empty;

    public Role? Role { get; set; }
}

/// <summary>角色分配。user_id 与 group_id 必须且只能有一个。</summary>
public sealed class RoleAssignment
{
    public Guid Id { get; set; }

    public Guid RoleId { get; set; }

    public Guid? UserId { get; set; }

    public Guid? GroupId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Role? Role { get; set; }

    public User? User { get; set; }

    public UserGroup? Group { get; set; }
}
