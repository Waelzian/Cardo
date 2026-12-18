namespace Cardo.Data.Entities;

/// <summary>
/// 路由策略的编辑态/历史读模型：APISIX 路由 ID 到保护类型、资源与方法级 Scope 的映射。
/// M1 由运维登记接口写入，M2 起由网关编译/发布写入同一张表。
/// Phase 2 起 hot path 使用编译进路由的 cardo-auth 配置；本表只参与编译与展示。
/// deployment_id 仅用于管理与按部署替换；M1 手工应急行为空。
/// </summary>
public sealed class GatewayRoutePolicy
{
    public string RouteId { get; set; } = string.Empty;

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public Guid? DeploymentId { get; set; }

    /// <summary>bearer / api_key / anonymous；session 留待 M5。</summary>
    public string Protection { get; set; } = string.Empty;

    public string? ResourceIdentifier { get; set; }

    /// <summary>JSON 对象 {"GET":["orders:read"],"POST":["orders:write"]}；仅 bearer 使用。</summary>
    public string MethodScopes { get; set; } = "{}";

    public bool Enabled { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; }
}

public static class RouteProtections
{
    public const string Bearer = "bearer";
    public const string Session = "session";
    public const string Anonymous = "anonymous";
    public const string ApiKey = "api_key";

    /// <summary>由 APISIX 原生认证插件保护；仅 native/hybrid 模式使用。</summary>
    public const string Native = "native";

    /// <summary>旧版本把匿名访问存为 public；入口统一归一化，新写入只使用 anonymous。</summary>
    private const string LegacyAnonymous = "public";

    public static bool IsValid(string value) => value is Bearer or Session or Anonymous or ApiKey or Native;

    public static bool IsHttpRouteValid(string value) => value is Bearer or Anonymous or ApiKey or Native;

    /// <summary>保护类型入口归一化：去空白、转小写，并把旧值 public 映射为 anonymous。</summary>
    public static string Normalize(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant() ?? string.Empty;
        return normalized == LegacyAnonymous ? Anonymous : normalized;
    }
}
