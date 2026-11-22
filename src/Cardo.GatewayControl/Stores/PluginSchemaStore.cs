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

    public async Task<IReadOnlyDictionary<string, JsonObject>> GetHttpSchemasAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId
                        && !x.Name.StartsWith(StreamPrefix))
            .ToListAsync(cancellationToken);

        return Parse(rows);
    }

    public async Task<IReadOnlyDictionary<string, JsonObject>> GetStreamSchemasAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId
                        && x.Name.StartsWith(StreamPrefix))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            x => x.Name[StreamPrefix.Length..],
            x => ParseSchema(x.Schema),
            StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<string>> GetNamesAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .Select(x => x.Name)
            .ToListAsync(cancellationToken);

    private static IReadOnlyDictionary<string, JsonObject> Parse(
        IEnumerable<Data.Entities.GatewayPluginCatalogEntry> rows)
        => rows.ToDictionary(
            x => x.Name,
            x => ParseSchema(x.Schema),
            StringComparer.Ordinal);

    private static JsonObject ParseSchema(string json)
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
}
