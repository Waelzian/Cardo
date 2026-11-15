namespace Mc609.Management.Contracts;

public sealed record RoleRefResponse(Guid Id, string Name, bool IsBuiltin);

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

public sealed record SetUserRolesRequest(Guid[] RoleIds);

public sealed record SetGroupRolesRequest(Guid[] RoleIds);
