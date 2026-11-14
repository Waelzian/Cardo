namespace Mc609.Data.Entities;

/// <summary>用户组。单组织模型下的灵活分组，不构成部门树。</summary>
public sealed class UserGroup
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>大写归一化后的组名，唯一索引建立在此列上。</summary>
    public string NormalizedName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<GroupMember> Members { get; set; } = [];
}

/// <summary>组成员关系。显式实体以便保存加入时间。</summary>
public sealed class GroupMember
{
    public Guid GroupId { get; set; }

    public Guid UserId { get; set; }

    public DateTimeOffset JoinedAt { get; set; }

    public UserGroup? Group { get; set; }

    public User? User { get; set; }
}
