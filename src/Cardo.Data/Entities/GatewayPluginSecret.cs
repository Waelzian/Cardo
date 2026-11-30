namespace Cardo.Data.Entities;

/// <summary>
/// 快照内的密文字段：SSL 私钥、credential key 与插件 schema 声明 encrypt_fields 的字段。
/// 快照 body 只存脱敏体；apply、补偿与回滚按此表解密，永不写入日志或步骤。
/// </summary>
public sealed class SnapshotSecret
{
    public Guid Id { get; set; }

    public Guid SnapshotId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    /// <summary>点路径，例如 key、plugins.key-auth.key、tls.client_key。</summary>
    public string FieldPath { get; set; } = string.Empty;

    /// <summary>Data Protection 密文。</summary>
    public string Ciphertext { get; set; } = string.Empty;

    public ConfigSnapshot? Snapshot { get; set; }
}

public static class PluginSecretOwnerKinds
{
    public const string Route = "route";
    public const string Global = "global";
    public const string ConsumerGroup = "consumer_group";
}

/// <summary>
/// 草稿插件密钥：插件配置中 schema encrypt_fields 字段的密文。
/// API 脱敏回显，更新时留空表示保持原值；发布时合并进 snapshot_secrets。
/// </summary>
public sealed class GatewayPluginSecret
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>取值见 <see cref="PluginSecretOwnerKinds"/>。</summary>
    public string OwnerKind { get; set; } = string.Empty;

    /// <summary>路由 UUID / 部署 UUID / 消费者组 UUID。</summary>
    public string OwnerId { get; set; } = string.Empty;

    /// <summary>点路径，例如 kafka-logger.brokers.sasl_config.password。</summary>
    public string FieldPath { get; set; } = string.Empty;

    public string Ciphertext { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// 部署探测到的插件 schema。目录随部署而异；预检要求发布用到的插件仍在已装载清单内。
/// </summary>
public sealed class GatewayPluginCatalogEntry
{
    public Guid DeploymentId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>APISIX 插件 schema 原文；encrypt_fields 在 schema 内部。</summary>
    public string Schema { get; set; } = "{}";

    /// <summary>APISIX 元数据 schema 原文；无 metadata_schema 时为 null。</summary>
    public string? MetadataSchema { get; set; }

    /// <summary>APISIX 消费者凭据 schema 原文；仅支持消费者凭据的插件有值。</summary>
    public string? ConsumerSchema { get; set; }

    /// <summary>探测时 APISIX 条目是否带 metadata_schema；元数据编辑的快速判断。</summary>
    public bool HasMetadataSchema { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
