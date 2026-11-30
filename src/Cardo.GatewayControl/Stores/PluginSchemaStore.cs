using System.Text.Json.Nodes;
using Cardo.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Stores;

/// <summary>
/// 部署探测到的插件 schema。HTTP 与 stream 同名插件用 stream: 前缀区分；
/// 未探测过的部署返回空集合，预检会提示重新探测。
/// </summary>
public sealed class PluginSchemaStore(CardoDbContext db)
{
    public const string StreamPrefix = "stream:";

    public async Task<PluginSchemaSet> GetAllAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var http = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var stream = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            if (row.Name.StartsWith(StreamPrefix, StringComparison.Ordinal))
            {
                stream[row.Name[StreamPrefix.Length..]] = ParseSchema(row.Schema);
            }
            else
            {
                http[row.Name] = ParseSchema(row.Schema);
            }
        }

        return new PluginSchemaSet(http, stream);
    }

    public async Task<IReadOnlyDictionary<string, JsonObject>> GetHttpSchemasAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => (await GetAllAsync(deploymentId, cancellationToken)).Http;

    /// <summary>部署探测到的插件元数据 schema；按插件名索引，stream: 条目不单列。</summary>
    public async Task<IReadOnlyDictionary<string, JsonObject>> GetMetadataSchemasAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId
                        && x.MetadataSchema != null
                        && !x.Name.StartsWith(StreamPrefix))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            x => x.Name,
            x => ParseSchema(x.MetadataSchema!),
            StringComparer.Ordinal);
    }

    public static JsonObject ParseSchema(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    /// <summary>读取某类原生认证插件的消费者凭据 schema；未探测到返回 null。</summary>
    public async Task<JsonObject?> GetConsumerSchemaAsync(
        Guid deploymentId,
        string plugin,
        CancellationToken cancellationToken)
    {
        var json = await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId && x.Name == plugin)
            .Select(x => x.ConsumerSchema)
            .FirstOrDefaultAsync(cancellationToken);

        return string.IsNullOrWhiteSpace(json) ? null : ParseSchema(json);
    }
}

/// <summary>按子系统分组的插件 schema；保存、编译与观测都按位置或资源类型选择。</summary>
public sealed record PluginSchemaSet(
    IReadOnlyDictionary<string, JsonObject> Http,
    IReadOnlyDictionary<string, JsonObject> Stream)
{
    public IReadOnlyDictionary<string, JsonObject> Select(bool stream)
        => stream ? Stream : Http;
}
