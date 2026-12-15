namespace Cardo.Identity.Models;

public sealed record RoleRef(Guid Id, string Name, bool IsBuiltin);

public sealed record RoleInfo(
    Guid Id,
    string Name,
    string? Description,
    bool IsBuiltin,
    IReadOnlyList<string> Permissions,
    int UserCount,
    int GroupCount,
    DateTimeOffset CreatedAt);

public sealed record PermissionInfo(string Value, string Group, string DisplayName, string? Description);

public sealed record PermissionsSnapshot(
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Roles,
    bool IsPlatformAdmin);
