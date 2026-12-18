namespace Cardo.Data.Entities;

/// <summary>
/// 部署级消费者：API Key 凭据主体。username 是不可变 slug，也是 APISIX 标识；
/// 业务 UUID 写 labels。消费者不绑定 IdP，不参与 Scope 与令牌签发。
/// </summary>
public sealed class GatewayConsumer
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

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

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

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
/// 消费者的一条 APISIX 凭据。type 是认证插件名（key-auth/basic-auth/jwt-auth/hmac-auth 等）；
/// 非密文字段存 config，密文字段按 field path 存独立表，明文只在创建时返回一次。
/// </summary>
public sealed class GatewayConsumerCredential
{
    public Guid Id { get; set; }

    public Guid ConsumerId { get; set; }

    /// <summary>APISIX 认证插件名，例如 key-auth、basic-auth、jwt-auth、hmac-auth。</summary>
    public string Type { get; set; } = "key-auth";

    public string? Name { get; set; }

    /// <summary>非密文身份字段（basic-auth 用户名、jwt-auth key、hmac access_key）；key-auth 为空。</summary>
    public string? Identifier { get; set; }

    /// <summary>首个密钥的前 8 个字符，仅用于列表识别。</summary>
    public string SecretPrefix { get; set; } = string.Empty;

    /// <summary>身份去重哈希；同一身份不能出现在两条凭据中。</summary>
    public string IdentityHash { get; set; } = string.Empty;

    /// <summary>非密文字段 JSON；密文字段不写入这里。</summary>
    public string Config { get; set; } = "{}";

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayConsumer? Consumer { get; set; }

    public ICollection<GatewayConsumerCredentialSecret> Secrets { get; set; } = [];
}

/// <summary>凭据的单个密文字段，field path 形如 plugins.basic-auth.password。</summary>
public sealed class GatewayConsumerCredentialSecret
{
    public Guid CredentialId { get; set; }

    public string FieldPath { get; set; } = string.Empty;

    /// <summary>Data Protection 密文。</summary>
    public string Ciphertext { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayConsumerCredential? Credential { get; set; }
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
