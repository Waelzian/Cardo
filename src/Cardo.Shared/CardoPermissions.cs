namespace Cardo.Shared;

/// <summary>平台权限清单。策略名与权限值一一对应，见 <see cref="PermissionPolicies"/>。</summary>
public static class CardoPermissions
{
    public const string ClaimType = "cardo:permission";

    /// <summary>通配权限，仅内置平台管理员角色拥有；拥有它即满足全部权限。</summary>
    public const string PlatformAdmin = "platform.admin";

    public const string PlatformRead = "platform.read";
    public const string PlatformSettingsRead = "platform.settings.read";
    public const string PlatformSettingsWrite = "platform.settings.write";

    public const string UsersRead = "users.read";
    public const string UsersWrite = "users.write";
    public const string GroupsRead = "groups.read";
    public const string GroupsWrite = "groups.write";
    public const string SessionsRead = "sessions.read";
    public const string SessionsRevoke = "sessions.revoke";

    public const string ClientsRead = "clients.read";
    public const string ClientsWrite = "clients.write";
    public const string ResourcesRead = "resources.read";
    public const string ResourcesWrite = "resources.write";
    public const string RolesRead = "roles.read";
    public const string RolesWrite = "roles.write";
    public const string SigningKeysRead = "signing_keys.read";
    public const string SigningKeysRotate = "signing_keys.rotate";
    public const string AuditRead = "audit.read";
    public const string GatewayRead = "gateway.read";
    public const string GatewayWrite = "gateway.write";
    public const string GatewayPublish = "gateway.publish";

    public const string ServersRead = "servers.read";
    public const string ServersWrite = "servers.write";
    public const string ServersOperate = "servers.operate";
    public const string ServersTerminal = "servers.terminal";
    public const string ServersFiles = "servers.files";
    public const string ServersApprove = "servers.approve";

    public const string AppsRead = "apps.read";
    public const string AppsWrite = "apps.write";
    public const string AppsDeploy = "apps.deploy";
    public const string AppsApprove = "apps.approve";

    public const string CertificatesRead = "certificates.read";
    public const string CertificatesWrite = "certificates.write";

    public static readonly IReadOnlyList<string> All =
    [
        PlatformAdmin,
        PlatformRead,
        PlatformSettingsRead,
        PlatformSettingsWrite,
        UsersRead,
        UsersWrite,
        GroupsRead,
        GroupsWrite,
        SessionsRead,
        SessionsRevoke,
        ClientsRead,
        ClientsWrite,
        ResourcesRead,
        ResourcesWrite,
        RolesRead,
        RolesWrite,
        SigningKeysRead,
        SigningKeysRotate,
        AuditRead,
        GatewayRead,
        GatewayWrite,
        GatewayPublish,
        ServersRead,
        ServersWrite,
        ServersOperate,
        ServersTerminal,
        ServersFiles,
        ServersApprove,
        AppsRead,
        AppsWrite,
        AppsDeploy,
        AppsApprove,
        CertificatesRead,
        CertificatesWrite,
    ];

    public static readonly IReadOnlyList<string> ReadOnly =
    [
        PlatformRead,
        PlatformSettingsRead,
        UsersRead,
        GroupsRead,
        SessionsRead,
        ClientsRead,
        ResourcesRead,
        RolesRead,
        SigningKeysRead,
        AuditRead,
        GatewayRead,
        ServersRead,
        AppsRead,
        CertificatesRead,
    ];

    public static bool IsKnown(string permission) => All.Contains(permission);
}

public static class CardoRoles
{
    public const string PlatformAdmin = "platform-admin";
    public const string PlatformViewer = "platform-viewer";
    public const string PlatformOperator = "platform-operator";
    public const string PlatformApprover = "platform-approver";

    public static readonly Guid PlatformAdminId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    public static readonly Guid PlatformViewerId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    public static readonly Guid PlatformOperatorId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    public static readonly Guid PlatformApproverId = Guid.Parse("44444444-4444-4444-8444-444444444444");
}

/// <summary>权限策略名。端点统一用 <c>RequireAuthorization(PermissionPolicies.For(...))</c>。</summary>
public static class PermissionPolicies
{
    public const string Prefix = "cardo:perm:";

    public static string For(string permission) => Prefix + permission;
}

/// <summary>平台内置 OIDC Scope。业务资源 Scope 由管理员创建。</summary>
public static class CardoScopes
{
    public const string OpenId = "openid";
    public const string Profile = "profile";
    public const string Email = "email";
    public const string Groups = "groups";
    public const string OfflineAccess = "offline_access";

    /// <summary>账户 API 的写入授权范围；只用于修改用户自己的显示名称。</summary>
    public const string ProfileWrite = "profile:write";

    /// <summary>控制面板以用户身份调用 IdP 管理/账户 API 的授权范围；只授予首方面板客户端。</summary>
    public const string Panel = "cardo.panel";

    public static readonly Guid OpenIdId = Guid.Parse("33333333-3333-4333-8333-333333333331");
    public static readonly Guid ProfileId = Guid.Parse("33333333-3333-4333-8333-333333333332");
    public static readonly Guid EmailId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    public static readonly Guid GroupsId = Guid.Parse("33333333-3333-4333-8333-333333333334");
    public static readonly Guid OfflineAccessId = Guid.Parse("33333333-3333-4333-8333-333333333335");
    public static readonly Guid ProfileWriteId = Guid.Parse("33333333-3333-4333-8333-333333333336");
    public static readonly Guid PanelId = Guid.Parse("33333333-3333-4333-8333-333333333337");

    public static readonly IReadOnlyList<string> PlatformScopes =
        [OpenId, Profile, Email, Groups, OfflineAccess, ProfileWrite, Panel];

    public static bool IsPlatformScope(string scope) => PlatformScopes.Contains(scope);
}

/// <summary>资源标识符格式：urn:cardo:resource:&lt;slug&gt;。</summary>
public static class CardoResourceIdentifiers
{
    public const string Prefix = "urn:cardo:resource:";

    public static bool IsValid(string identifier)
        => identifier.StartsWith(Prefix, StringComparison.Ordinal)
           && identifier.Length > Prefix.Length
           && identifier.Length <= 512;
}
