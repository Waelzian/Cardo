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
        IReadOnlyList<ApisixPluginSchemaEntry> stream = [];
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

        foreach (var entry in http)
        {
            db.GatewayPluginCatalogEntries.Add(new GatewayPluginCatalogEntry
            {
                DeploymentId = deployment.Id,
                Name = entry.Name,
                Schema = entry.Schema.ToJsonString(),
                MetadataSchema = entry.MetadataSchema?.ToJsonString(),
                HasMetadataSchema = entry.HasMetadataSchema,
                UpdatedAt = now,
            });
        }

        foreach (var entry in stream)
        {
            db.GatewayPluginCatalogEntries.Add(new GatewayPluginCatalogEntry
            {
                DeploymentId = deployment.Id,
                Name = PluginSchemaStore.StreamPrefix + entry.Name,
                Schema = entry.Schema.ToJsonString(),
                MetadataSchema = entry.MetadataSchema?.ToJsonString(),
                HasMetadataSchema = entry.HasMetadataSchema,
                UpdatedAt = now,
            });
        }

        var hash = HashCatalog(http, stream);
        var streamErrorValue = streamError ?? probeError;

        await db.SaveChangesAsync(cancellationToken);

        // 部署行上的目录元数据高频更新，走 ExecuteUpdate 避开 xmin 并发令牌。
        await db.GatewayDeployments
            .Where(x => x.Id == deployment.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.PluginInventoryHash, hash)
                    .SetProperty(x => x.PluginCatalogHash, hash)
                    .SetProperty(x => x.PluginCatalogUpdatedAt, now)
                    .SetProperty(x => x.StreamSupported, streamSupported)
                    .SetProperty(x => x.StreamProbeError, streamErrorValue)
                    .SetProperty(x => x.StreamProbedAt, now),
                cancellationToken);

        return new PluginSyncResult(
            http.Count,
            stream.Count,
            streamSupported,
            streamErrorValue,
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

        var httpEntries = entries
            .Where(x => !x.Name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal))
            .ToDictionary(x => x.Name, StringComparer.Ordinal);

        var typed = PluginCatalog.Plugins
            .Select(plugin =>
            {
                httpEntries.TryGetValue(plugin.Name, out var entry);
                return PluginCatalog.ToDefinitionResponse(
                    plugin,
                    entry is null ? null : PluginSchemaStore.ParseSchema(entry.Schema),
                    entry?.HasMetadataSchema);
            })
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

                // 已类型化的 stream 插件由类型化表单提供，避免同名重复出现。
                if (typedNames.Contains(name) || !IsUserConfigurable(name))
                {
                    continue;
                }

                schemaDriven.Add(ToSchemaPlugin(
                    name,
                    [PluginPositions.Stream],
                    entry,
                    isStream: true));
                continue;
            }

            if (typedNames.Contains(name) || !IsUserConfigurable(name))
            {
                continue;
            }

            schemaDriven.Add(ToSchemaPlugin(name, PositionsForCatalog(name), entry, isStream: false));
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

    /// <summary>HTTP 目录的位置视图：去掉 stream，只保留 HTTP 可挂载位置。</summary>
    private static IReadOnlyList<string> PositionsForCatalog(string name)
    {
        var positions = PluginSupport.Positions(name)
            .Where(x => x != PluginPositions.Stream)
            .ToList();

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

    private static SchemaPluginResponse ToSchemaPlugin(
        string name,
        IReadOnlyList<string> positions,
        GatewayPluginCatalogEntry entry,
        bool isStream)
        => new(
            name,
            positions,
            entry.HasMetadataSchema,
            isStream,
            PluginSupport.RequiresConsumer(name),
            PluginSupport.RequiresApiKeyAuth(name),
            PluginSupport.RequiredUpstreamScheme(name),
            PluginSupport.EncryptFields(name, PluginSchemaStore.ParseSchema(entry.Schema)));

    private static string StripStreamPrefix(string name)
        => name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal)
            ? name[PluginSchemaStore.StreamPrefix.Length..]
            : name;

    private static string HashCatalog(
        IReadOnlyList<ApisixPluginSchemaEntry> http,
        IReadOnlyList<ApisixPluginSchemaEntry> stream)
    {
        var builder = new StringBuilder();

        foreach (var entry in http.OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            builder.Append("http:").Append(entry.Name).Append(':')
                .Append(ResourceNormalizer.Hash(entry.Schema)).Append(':')
                .Append(entry.MetadataSchema is null ? "-" : ResourceNormalizer.Hash(entry.MetadataSchema))
                .Append('\n');
        }

        foreach (var entry in stream.OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            builder.Append("stream:").Append(entry.Name).Append(':')
                .Append(ResourceNormalizer.Hash(entry.Schema)).Append(':')
                .Append(entry.MetadataSchema is null ? "-" : ResourceNormalizer.Hash(entry.MetadataSchema))
                .Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())))
            .ToLowerInvariant();
    }
}
