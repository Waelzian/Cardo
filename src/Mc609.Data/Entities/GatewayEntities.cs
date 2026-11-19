namespace Mc609.Data.Entities;

/// <summary>网关路由的保护类型。</summary>
public static class GatewayProtections
{
    /// <summary>要求 opaque 访问令牌，由网关换取内部 JWT 后转发。</summary>
    public const string Bearer = "bearer";

    /// <summary>SSR 应用自己的页面会话；网关不做平台级鉴权。</summary>
    public const string Session = "session";

    /// <summary>公开路由，不要求任何令牌。</summary>
    public const string Public = "public";

    public static readonly IReadOnlyList<string> All = [Bearer, Session, Public];

    public static bool IsValid(string value) => All.Contains(value);
}

/// <summary>
/// 业务应用只负责路由分组与生命周期，不是 OIDC 客户端。
/// 名称是稳定 slug，进入路由标识与审计，创建后不可修改。
/// </summary>
public sealed class GatewayApplication
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<GatewayRoute> Routes { get; set; } = [];
}

/// <summary>上游集群。阶段 4 只用 YARP 默认轮询；高级参数留在 <see cref="YarpJson"/>。</summary>
public sealed class GatewayCluster
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>YARP 原生集群参数的 JSON 扩展，阶段 4 只允许 metadata。</summary>
    public string YarpJson { get; set; } = "{}";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<GatewayDestination> Destinations { get; set; } = [];

    public ICollection<GatewayRoute> Routes { get; set; } = [];
}

/// <summary>目标实例。地址是绝对 http/https URI，名称只用于展示与稳定 ID。</summary>
public sealed class GatewayDestination
{
    public Guid Id { get; set; }

    public Guid ClusterId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    /// <summary>YARP DestinationConfig.Host，覆盖上游 Host 头；为空表示沿用请求 Host。</summary>
    public string? Host { get; set; }

    /// <summary>YARP 目标实例 metadata，string → string。</summary>
    public string MetadataJson { get; set; } = "{}";

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayCluster? Cluster { get; set; }
}

/// <summary>
/// 路由。平台语义（保护类型、资源、必需 Scope、剥离 Authorization）是类型化列，
/// YARP 原生高级参数放在 <see cref="YarpJson"/>，表单未展示的已知字段保存时原样保留。
/// </summary>
public sealed class GatewayRoute
{
    public Guid Id { get; set; }

    public Guid ApplicationId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public Guid ClusterId { get; set; }

    /// <summary>取值见 <see cref="GatewayProtections"/>。</summary>
    public string Protection { get; set; } = GatewayProtections.Public;

    /// <summary>仅 bearer 必填；令牌 aud 必须等于该值。</summary>
    public string? ResourceIdentifier { get; set; }

    /// <summary>仅 bearer 可非空；ALL-of 语义。</summary>
    public string[] RequiredScopes { get; set; } = [];

    /// <summary>仅非 bearer 生效；bearer 固定剥离 opaque 令牌。</summary>
    public bool StripAuthorization { get; set; } = true;

    public string[] Hosts { get; set; } = [];

    public string? PathPrefix { get; set; }

    /// <summary>为空时由 path_prefix 生成 {prefix}/{**catch-all}。</summary>
    public string? PathPattern { get; set; }

    public bool StripPrefix { get; set; } = true;

    public string[] Methods { get; set; } = [];

    public int Order { get; set; }

    /// <summary>YARP 原生路由参数的 JSON 扩展，阶段 4 只允许 metadata。</summary>
    public string YarpJson { get; set; } = "{}";

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayApplication? Application { get; set; }

    public GatewayCluster? Cluster { get; set; }
}

/// <summary>
/// 编译后的不可变 YARP 配置快照。运行面只读这一张表与 published_pointer。
/// </summary>
public sealed class GatewayConfigSnapshot
{
    public Guid Id { get; set; }

    /// <summary>由 gateway.config_snapshot_version_seq 生成，单调递增且唯一。</summary>
    public long Version { get; set; }

    /// <summary>快照载荷契约版本；载荷结构变化时递增。</summary>
    public int SchemaVersion { get; set; }

    /// <summary>编译使用的 YARP 版本；升级后即使载荷相同也重新编译。</summary>
    public string YarpVersion { get; set; } = string.Empty;

    public string Payload { get; set; } = "{}";

    public string Hash { get; set; } = string.Empty;

    /// <summary>auto：阶段 4 保存；publish：阶段 5 发布。</summary>
    public string Source { get; set; } = "auto";

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }
}

/// <summary>单行指针，指向当前生效快照。</summary>
public sealed class GatewayPublishedPointer
{
    public short Id { get; set; } = 1;

    public Guid SnapshotId { get; set; }

    public long Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }
}
