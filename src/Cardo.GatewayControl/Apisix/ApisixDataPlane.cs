using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Apisix;

/// <summary>APISIX Admin API 的 <see cref="IGatewayDataPlane"/> 实现，全部委托给现有客户端。</summary>
public sealed class ApisixDataPlane(ApisixAdminClient client) : IGatewayDataPlane
{
    public string AdapterName => "apisix";

    public Task<ApisixProbeResult> ProbeAsync(
        ApisixConnection connection,
        DataPlaneKey key,
        CancellationToken cancellationToken)
        => key == DataPlaneKey.Viewer
            ? client.ProbeViewerProbeAsync(connection, cancellationToken)
            : client.ProbeAsync(connection, cancellationToken);

    public async Task<ApisixCallResult> ValidateKeyAsync(
        ApisixConnection connection,
        DataPlaneKey key,
        CancellationToken cancellationToken)
    {
        if (key == DataPlaneKey.Viewer)
        {
            return await client.ProbeViewerAsync(connection, cancellationToken);
        }

        var probe = await client.ProbeAsync(connection, cancellationToken);
        return new ApisixCallResult(probe.Reachable, probe.StatusCode ?? 0, probe.Error);
    }

    public Task<IReadOnlyList<ApisixObservedResource>> ListResourcesAsync(
        ApisixConnection connection,
        string kind,
        CancellationToken cancellationToken)
        => client.ListResourcesAsync(connection, kind, cancellationToken);

    public Task<IReadOnlyList<ApisixObservedResource>> ListCredentialsAsync(
        ApisixConnection connection,
        string username,
        CancellationToken cancellationToken)
        => client.ListCredentialsAsync(connection, username, cancellationToken);

    public Task<ApisixResourceRead> GetResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
        => client.GetResourceAsync(connection, kind, resourceId, cancellationToken);

    public Task<ApisixCallResult> ValidateSchemaAsync(
        ApisixConnection connection,
        string kind,
        JsonNode body,
        CancellationToken cancellationToken)
        => client.ValidateSchemaAsync(connection, kind, body, cancellationToken);

    public Task<ApisixWriteResult> PutResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        JsonNode body,
        CancellationToken cancellationToken)
        => client.PutResourceAsync(connection, kind, resourceId, body, cancellationToken);

    public Task<ApisixWriteResult> DeleteResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
        => client.DeleteResourceAsync(connection, kind, resourceId, cancellationToken);

    public Task<IReadOnlyList<ApisixPluginSchemaEntry>> GetPluginSchemasAsync(
        ApisixConnection connection,
        string? subsystem,
        CancellationToken cancellationToken)
        => client.GetPluginSchemasAsync(connection, subsystem, cancellationToken);

    public Task<System.Text.Json.Nodes.JsonObject?> GetConsumerSchemaAsync(
        ApisixConnection connection,
        string plugin,
        CancellationToken cancellationToken)
        => client.GetConsumerSchemaAsync(connection, plugin, cancellationToken);

    public Task<IReadOnlyList<string>> ListPluginsAsync(
        ApisixConnection connection,
        CancellationToken cancellationToken,
        string? subsystem = null)
        => client.ListPluginsAsync(connection, cancellationToken, subsystem);
}
