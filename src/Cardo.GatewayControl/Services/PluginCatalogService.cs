using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed record PluginSyncResult(
    int HttpCount,
    int StreamCount,
    bool? StreamSupported,
    string? StreamError,
    string Hash);

/// <summary>
/// 部署级插件目录：探测时同步 HTTP/stream 插件清单与 schema，
/// 按类型化、schema 驱动、系统生成、拒绝与身份覆盖分类。
/// </summary>
public sealed class PluginCatalogService(
    CardoDbContext db,
    ApisixAdminClient apisix,
    IClock clock)
{
    public async Task<PluginSyncResult> SyncAsync(
        GatewayDeployment deployment,
        ApisixConnection connection,
        CancellationToken cancellationToken)
    {
        var http = await apisix.GetPluginSchemasAsync(connection, null, cancellationToken);
        IReadOnlyDictionary<string, JsonObject> stream =
            new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        string? streamError = null;

        try
        {
            stream = await apisix.GetPluginSchemasAsync(connection, "stream", cancellationToken);
        }
        catch (ApisixException ex) when (ex.StatusCode is 400 or 404)
        {
            streamError = "该 APISIX 未暴露 stream 插件目录。";
        }

        var (streamSupported, probeError) = await ProbeStreamAsync(connection, cancellationToken);

        var existing = await db.GatewayPluginCatalogEntries
            .Where(x => x.DeploymentId == deployment.Id)
            .ToListAsync(cancellationToken);

        db.GatewayPluginCatalogEntries.RemoveRange(existing);

        var now = clock.UtcNow;

        foreach (var pair in http)
        {
            db.GatewayPluginCatalogEntries.Add(new GatewayPluginCatalogEntry
            {
                DeploymentId = deployment.Id,
                Name = pair.Key,
                Schema = pair.Value.ToJsonString(),
                UpdatedAt = now,
            });
        }

        foreach (var pair in stream)
        {
            db.GatewayPluginCatalogEntries.Add(new GatewayPluginCatalogEntry
            {
                DeploymentId = deployment.Id,
                Name = PluginSchemaStore.StreamPrefix + pair.Key,
                Schema = pair.Value.ToJsonString(),
                UpdatedAt = now,
            });
        }

        var hash = HashCatalog(http, stream);

        deployment.PluginInventoryHash = hash;
        deployment.PluginCatalogHash = hash;
        deployment.PluginCatalogUpdatedAt = now;
        deployment.StreamSupported = streamSupported;
        deployment.StreamProbeError = streamError ?? probeError;
        deployment.StreamProbedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        return new PluginSyncResult(
            http.Count,
            stream.Count,
            streamSupported,
            deployment.StreamProbeError,
            hash);
    }

    public async Task<DeploymentPluginCatalogResponse> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(
                                 x => x.Id == deploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var entries = await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var typed = PluginCatalog.Plugins
            .Select(PluginCatalog.ToDefinitionResponse)
            .ToList();
        var typedNames = PluginCatalog.Plugins
            .Select(x => x.Name)
            .ToHashSet(StringComparer.Ordinal);

        var schemaDriven = new List<SchemaPluginResponse>();
        var streamNames = new List<string>();

        foreach (var entry in entries)
        {
            var streamEntry = entry.Name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal);
            var name = streamEntry ? entry.Name[PluginSchemaStore.StreamPrefix.Length..] : entry.Name;

            if (streamEntry)
            {
                streamNames.Add(name);

                if (IsUserConfigurable(name))
                {
                    schemaDriven.Add(new SchemaPluginResponse(
                        name,
                        [PluginPositions.Stream],
                        PluginSupport.HasMetadataSchema(name, entry.Schema),
                        true));
                }

                continue;
            }

            if (typedNames.Contains(name) || !IsUserConfigurable(name))
            {
                continue;
            }

            schemaDriven.Add(new SchemaPluginResponse(
                name,
                PositionsForCatalog(name),
                PluginSupport.HasMetadataSchema(name, entry.Schema),
                false));
        }

        return new DeploymentPluginCatalogResponse(
            deploymentId,
            deployment.ApisixVersion,
            deployment.PluginCatalogHash,
            deployment.PluginCatalogUpdatedAt,
            entries.Count(x => !x.Name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal)),
            streamNames.Count,
            typed,
            schemaDriven
                .OrderBy(x => x.Name, StringComparer.Ordinal)
                .ToList(),
            streamNames.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            PluginSupport.Rejected,
            PluginSupport.IdentityCovered
                .Select(x => new AuthPluginResponse(x.Name, x.CoveredBy))
                .ToList());
    }

    public async Task<IReadOnlyList<PluginSchemaResponse>> GetSchemasAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var entries = await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return entries
            .Where(x => IsUserConfigurable(StripStreamPrefix(x.Name)))
            .Select(x => new PluginSchemaResponse(x.Name, x.Schema))
            .ToList();
    }

    private async Task<(bool? Supported, string? Error)> ProbeStreamAsync(
        ApisixConnection connection,
        CancellationToken cancellationToken)
    {
        try
        {
            await apisix.ListResourcesAsync(
                connection,
                ApisixResourceKinds.StreamRoute,
                cancellationToken);
            return (true, null);
        }
        catch (ApisixException ex) when (ex.StatusCode == 400)
        {
            return (false, "该部署未启用 APISIX stream 模式。");
        }
        catch (Exception)
        {
            return (null, "stream 模式探测失败。");
        }
    }

    private static bool IsUserConfigurable(string name)
        => !PluginSupport.IsRejected(name)
           && !PluginSupport.IsIdentityCovered(name)
           && !PluginSupport.IsSystemGenerated(name);

    private static IReadOnlyList<string> PositionsForCatalog(string name)
    {
        var positions = PluginSupport.Positions(name).ToList();

        if (name == "cors" || PluginSupport.IsSystemGenerated(name))
        {
            positions.Remove(PluginPositions.Global);
        }

        if (PluginSupport.IsSystemGenerated(name))
        {
            positions.Remove(PluginPositions.ConsumerGroup);
        }

        return positions;
    }

    private static string StripStreamPrefix(string name)
        => name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal)
            ? name[PluginSchemaStore.StreamPrefix.Length..]
            : name;

    private static string HashCatalog(
        IReadOnlyDictionary<string, JsonObject> http,
        IReadOnlyDictionary<string, JsonObject> stream)
    {
        var builder = new StringBuilder();

        foreach (var pair in http.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            builder.Append("http:").Append(pair.Key).Append(':')
                .Append(ResourceNormalizer.Hash(pair.Value)).Append('\n');
        }

        foreach (var pair in stream.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            builder.Append("stream:").Append(pair.Key).Append(':')
                .Append(ResourceNormalizer.Hash(pair.Value)).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())))
            .ToLowerInvariant();
    }
}
