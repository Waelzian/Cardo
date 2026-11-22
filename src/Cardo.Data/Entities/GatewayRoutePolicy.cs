namespace Cardo.Data.Entities;

/// <summary>
/// 身份边缘的路由策略读模型：APISIX 路由 ID 到保护类型、资源与必需 Scope 的映射。
/// M1 由运维登记接口写入，M2 由网关编译/发布写入同一张表；IdentityEdge 只读。
/// deployment_id 仅用于管理与按部署替换；M1 手工应急行为空。
/// </summary>
public sealed class GatewayRoutePolicy
{
    public string RouteId { get; set; } = string.Empty;

    public Guid? DeploymentId { get; set; }

    /// <summary>bearer / session / public。</summary>
    public string Protection { get; set; } = string.Empty;

    public string? ResourceIdentifier { get; set; }

    /// <summary>空格分隔的 Scope 列表；bearer 路由必须非空。</summary>
    public string RequiredScopes { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; }
}

public static class RouteProtections
{
    public const string Bearer = "bearer";
    public const string Session = "session";
    public const string Public = "public";

    public static bool IsValid(string value) => value is Bearer or Session or Public;
}
