using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Apisix;

/// <summary>探测/校验使用的密钥角色。</summary>
public enum DataPlaneKey
{
    Admin,
    Viewer,
}

/// <summary>
/// 数据面适配器边界（ADR-0035）：发布、预检、观测、漂移与目录只依赖此接口。
/// 本期唯一实现是 <see cref="ApisixDataPlane"/>；未来第二个数据面按同一契约接入。
/// </summary>
public interface IGatewayDataPlane
{
    string AdapterName { get; }

    Task<ApisixProbeResult> ProbeAsync(
        ApisixConnection connection,
        DataPlaneKey key,
        CancellationToken cancellationToken);

    /// <summary>用指定 key 做一次真实读请求，用于发布前校验两把 key。</summary>
    Task<ApisixCallResult> ValidateKeyAsync(
        ApisixConnection connection,
        DataPlaneKey key,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ApisixObservedResource>> ListResourcesAsync(
        ApisixConnection connection,
        string kind,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ApisixObservedResource>> ListCredentialsAsync(
        ApisixConnection connection,
        string username,
        CancellationToken cancellationToken);

    Task<ApisixResourceRead> GetResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        CancellationToken cancellationToken);

    Task<ApisixCallResult> ValidateSchemaAsync(
        ApisixConnection connection,
        string kind,
        JsonNode body,
        CancellationToken cancellationToken);

    Task<ApisixWriteResult> PutResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        JsonNode body,
        CancellationToken cancellationToken);

    Task<ApisixWriteResult> DeleteResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ApisixPluginSchemaEntry>> GetPluginSchemasAsync(
        ApisixConnection connection,
        string? subsystem,
        CancellationToken cancellationToken);

    /// <summary>读取插件的消费者凭据 schema；不支持消费者凭据时返回 null。</summary>
    Task<System.Text.Json.Nodes.JsonObject?> GetConsumerSchemaAsync(
        ApisixConnection connection,
        string plugin,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListPluginsAsync(
        ApisixConnection connection,
        CancellationToken cancellationToken,
        string? subsystem = null);
}
