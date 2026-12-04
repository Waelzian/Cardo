using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 认证平面：由部署身份模式与路由保护类型共同决定。
/// Cardo 平面使用 Cardo 身份链路；Native 平面使用 APISIX 认证插件；None 不认证。
/// </summary>
public static class RouteAuthPlanes
{
    public const string Cardo = "cardo";
    public const string Native = "native";
    public const string None = "none";

    public static string Resolve(string identityMode, string? protection)
    {
        if (protection == RouteProtections.Native)
        {
            return Native;
        }

        if (protection is RouteProtections.Bearer or RouteProtections.ApiKey)
        {
            return Cardo;
        }

        return None;
    }

    public static bool IsNative(string plane) => plane == Native;
}

/// <summary>单个插件在给定认证平面上的准入结论。</summary>
public sealed record AuthPluginAccess(
    bool Allowed,
    bool Generated,
    string? Reason,
    string? CredentialType);

/// <summary>
/// 认证插件准入矩阵。保存校验、编译、插件目录与界面提示都从这里派生，
/// 避免部署级 UsesCardo 与路由保护类型各算一套。
/// </summary>
public static class AuthPluginPolicy
{
    public static AuthPluginAccess Decide(string plugin, string position, string plane)
    {
        if (plugin == "traffic-split")
        {
            // 分流始终由路由的 trafficSplit 字段生成，任何平面都不允许手配。
            return new AuthPluginAccess(false, true, "traffic_split", null);
        }

        if (PluginSupport.IsIdentityCovered(plugin))
        {
            return plane == RouteAuthPlanes.Native && position == PluginPositions.Route
                ? new AuthPluginAccess(true, false, null, CredentialTypeFor(plugin))
                : new AuthPluginAccess(false, false, "identity_covered", null);
        }

        if (plugin == "cardo-auth")
        {
            return plane == RouteAuthPlanes.Cardo
                ? new AuthPluginAccess(false, true, "generated", null)
                : new AuthPluginAccess(false, false, "no_auth_plane", null);
        }

        if (plugin is "forward-auth" or "key-auth" or "consumer-restriction")
        {
            if (plane == RouteAuthPlanes.Native && position == PluginPositions.Route)
            {
                return new AuthPluginAccess(true, false, null, CredentialTypeFor(plugin));
            }

            return plane == RouteAuthPlanes.Cardo
                ? new AuthPluginAccess(false, true, "generated", null)
                : new AuthPluginAccess(false, false, "no_auth_plane", null);
        }

        return new AuthPluginAccess(true, false, null, null);
    }

    /// <summary>插件对应的原生消费者凭据类型；null 表示不需要凭据。</summary>
    public static string? CredentialTypeFor(string plugin) => plugin switch
    {
        "key-auth" => "key-auth",
        "basic-auth" => "basic-auth",
        "jwt-auth" => "jwt-auth",
        "hmac-auth" => "hmac-auth",
        "oauth2" => "oauth2",
        _ => null,
    };

    /// <summary>凭据的身份字段；用于唯一性判断与列表展示。</summary>
    public static string? IdentityFieldFor(string type) => type switch
    {
        "key-auth" => "key",
        "basic-auth" => "username",
        "jwt-auth" => "key",
        "hmac-auth" => "access_key",
        "oauth2" => "client_id",
        _ => null,
    };

    /// <summary>Cardo 平面按保护类型生成的插件；用于目录与界面的“系统生成”提示。</summary>
    public static string? GeneratedBy(string plugin) => plugin switch
    {
        "cardo-auth" => "bearer",
        "forward-auth" => "bearer",
        "key-auth" or "consumer-restriction" => "api_key",
        "traffic-split" => "traffic-split",
        _ => null,
    };

    public static string ReasonMessage(string plugin, AuthPluginAccess access) => access.Reason switch
    {
        "identity_covered" => $"插件 {plugin} 由 Cardo 身份链路覆盖，只能用于原生认证路由。",
        "generated" => $"插件 {plugin} 由保护类型生成，不能手工配置。",
        "no_auth_plane" => $"插件 {plugin} 需要对应的认证平面；请先检查路由的认证方式。",
        "traffic_split" => $"插件 {plugin} 由分流字段生成，不能手工配置。",
        _ => $"插件 {plugin} 不能挂在当前路由。",
    };
}
