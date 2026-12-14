namespace Cardo.Identity.Contracts;

public sealed record GroupResponse(
    Guid Id,
    string Name,
    string? Description,
    int MemberCount,
    DateTimeOffset CreatedAt);

public sealed record CreateGroupRequest(string Name, string? Description);

public sealed record UpdateGroupRequest(string Name, string? Description);

public sealed record SetGroupRolesRequest(Guid[] RoleIds);

public sealed record RoleResponse(
    Guid Id,
    string Name,
    string? Description,
    bool IsBuiltin,
    IReadOnlyList<string> Permissions,
    int UserCount,
    int GroupCount,
    DateTimeOffset CreatedAt);

public sealed record PermissionResponse(
    string Value,
    string Group,
    string DisplayName,
    string? Description);

public sealed record CreateRoleRequest(string Name, string? Description, string[]? Permissions);

public sealed record UpdateRoleRequest(string Name, string? Description, string[]? Permissions);
