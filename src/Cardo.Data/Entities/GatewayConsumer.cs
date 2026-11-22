namespace Cardo.Data.Entities;

/// <summary>
/// 部署级消费者：API Key 凭据主体。username 是不可变 slug，也是 APISIX 标识；
/// 业务 UUID 写 labels。消费者不绑定 IdP，不参与 Scope 与令牌签发。
/// </summary>
public sealed class GatewayConsumer
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>不可变 slug；APISIX consumer 的 username。</summary>
    public string Username { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public Guid? ConsumerGroupId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public GatewayConsumerGroup? ConsumerGroup { get; set; }

    public ICollection<GatewayConsumerCredential> Credentials { get; set; } = [];
}

/// <summary>部署级消费者组：消费者集合与组级插件配置。</summary>
public sealed class GatewayConsumerGroup
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>组级插件 JSON；只允许非认证插件。</summary>
    public string Plugins { get; set; } = "{}";

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public ICollection<GatewayConsumer> Consumers { get; set; } = [];
}

/// <summary>
/// 消费者的一把 API Key。key 密文存储、只回显前缀，明文只在创建响应出现一次；
/// 过期与撤销由 credential_sync 系统发布在 60 秒内从数据面移除。
/// </summary>
public sealed class GatewayConsumerCredential
{
    public Guid Id { get; set; }

    public Guid ConsumerId { get; set; }

    public string? Name { get; set; }

    public string KeyCiphertext { get; set; } = string.Empty;

    /// <summary>前 8 个字符，用于列表识别。</summary>
    public string KeyPrefix { get; set; } = string.Empty;

    /// <summary>SHA-256 十六进制；观测与漂移只比较哈希。</summary>
    public string KeyHash { get; set; } = string.Empty;

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayConsumer? Consumer { get; set; }
}

/// <summary>部署级全局插件单例。每个部署最多一条，编译为 global_rule。</summary>
public sealed class GatewayGlobalPlugin
{
    public Guid DeploymentId { get; set; }

    public string Plugins { get; set; } = "{}";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}
