namespace Cardo.Shared;

/// <summary>项目与环境空间模型的默认标识、请求头与角色/层级常量。</summary>
public static class WorkspaceDefaults
{
    public static readonly Guid DefaultProjectId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public const string DefaultProjectSlug = "default";
    public const string DefaultProjectName = "Default";

    public static readonly Guid DefaultEnvironmentId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public const string DefaultEnvironmentSlug = "default";
    public const string DefaultEnvironmentName = "Default";

    public const string EnvironmentHeader = "X-Cardo-Environment";
}

public static class EnvironmentTiers
{
    public const string Development = "development";
    public const string Staging = "staging";
    public const string Production = "production";

    public static readonly IReadOnlyList<string> All =
    [
        Development,
        Staging,
        Production,
    ];
}

public static class EnvironmentRoles
{
    public const string Admin = "admin";
    public const string Operator = "operator";
    public const string Viewer = "viewer";

    public static readonly IReadOnlyList<string> All =
    [
        Admin,
        Operator,
        Viewer,
    ];
}
