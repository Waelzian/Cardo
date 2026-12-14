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
    string Hash,
    bool? CardoAuthPresent,
    bool CatalogKept = false,
    string? Warning = null);

/// <summary>
/// 部署级插件目录：探测时同步 HTTP/stream 插件清单与 schema，
/// 按类型化、schema 驱动、系统生成、拒绝与身份覆盖分类。
/// </summary>
public sealed class PluginCatalogService(
    CardoDbContext db,
    IGatewayDataPlane apisix,
    PluginPolicyService pluginPolicies,
    IClock clock)
{
    public async Task<PluginSyncResult> SyncAsync(
        GatewayDeployment deployment,
        ApisixConnection connection,
        CancellationToken cancellationToken,
        string? apisixVersion = null)
    {
        var http = await apisix.GetPluginSchemasAsync(connection, null, cancellationToken);
        IReadOnlyList<ApisixPluginSchemaEntry> stream = [];
        string? streamError = null;

        // 认证插件的消费者凭据 schema 用于原生消费者凭据表单与密文字段识别。
        var credentialPlugins = PluginSupport.IdentityCovered
            .Select(x => x.Name)
            .Append("key-auth")
            .ToHashSet(StringComparer.Ordinal);
        var enriched = new List<ApisixPluginSchemaEntry>(http.Count);

        foreach (var entry in http)
        {
            if (!credentialPlugins.Contains(entry.Name))
            {
                enriched.Add(entry);
                continue;
            }

            JsonObject? consumerSchema = null;

            try
            {
                consumerSchema = await apisix.GetConsumerSchemaAsync(
                    connection,
                    entry.Name,
                    cancellationToken);
            }
            catch (ApisixException)
            {
                // 单个插件的消费者 schema 探测失败不影响整份目录。
            }

            enriched.Add(entry with { ConsumerSchema = consumerSchema });
        }

        http = enriched;

        try
        {
            stream = await apisix.GetPluginSchemasAsync(connection, "stream", cancellationToken);
        }
        catch (ApisixException ex) when (ex.StatusCode is 400 or 404)
        {
            streamError = "该 APISIX 未暴露 stream 插件目录。";
        }

        var (streamSupported, probeError) = await ProbeStreamAsync(connection, cancellationToken);

        // 探测成功但 HTTP 目录为空通常是代理/响应结构异常；保留上次目录，避免货架被清空。
        if (http.Count == 0)
        {
            return new PluginSyncResult(
                0,
                stream.Count,
                streamSupported,
                streamError ?? probeError,
                deployment.PluginCatalogHash ?? string.Empty,
                CardoAuthPresent: null,
                CatalogKept: true,
                Warning: "插件目录为空，已保留上次探测结果。");
        }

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
                ConsumerSchema = entry.ConsumerSchema?.ToJsonString(),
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

        // 能力档案：与插件目录同批写入，供升级检查对比实时探测。
        var capability = await db.DeploymentCapabilities
            .FirstOrDefaultAsync(x => x.DeploymentId == deployment.Id, cancellationToken);

        if (capability is null)
        {
            capability = new DeploymentCapability { DeploymentId = deployment.Id };
            db.DeploymentCapabilities.Add(capability);
        }

        var capabilityWarnings = new List<string>();

        if (streamErrorValue is not null)
        {
            capabilityWarnings.Add(streamErrorValue);
        }

        capability.ApisixVersion = apisixVersion ?? deployment.ApisixVersion;
        capability.CardoAuthPresent = http.Any(x => x.Name == "cardo-auth");
        capability.HttpPlugins = new JsonArray(http.Select(x => (JsonNode)JsonValue.Create(x.Name)!).ToArray()).ToJsonString();
        capability.StreamPlugins = new JsonArray(stream.Select(x => (JsonNode)JsonValue.Create(x.Name)!).ToArray()).ToJsonString();
        capability.HttpPluginCount = http.Count;
        capability.StreamPluginCount = stream.Count;
        capability.StreamSupported = streamSupported;
        capability.CatalogHash = hash;
        capability.Warnings = new JsonArray(capabilityWarnings.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray()).ToJsonString();
        capability.ProbedAt = now;
        capability.UpdatedAt = now;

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
            hash,
            capability.CardoAuthPresent);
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

        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);
        var typed = new List<PluginDefinitionResponse>();

        foreach (var definition in PluginCatalog.Plugins)
        {
            var effective = policy.Find(definition.Name);

            if (effective is null
                || !effective.Enabled
                || !effective.Positions.Any(position => position != PluginPositions.Stream))
            {
                continue;
            }

            typed.Add(PluginCatalog.ToDefinitionResponse(
                definition with { Positions = effective.Positions },
                effective.Schema,
                effective.MetadataSchema is not null,
                effective.Available,
                effective.Trusted,
                effective.Warning,
                effective.Source,
                effective.Source == PluginSources.Override,
                effective.AuthPlane,
                effective.GeneratedBy,
                effective.RequiresCredentialType));
        }

        var schemaDriven = new List<SchemaPluginResponse>();
        var streamNames = new List<string>();

        foreach (var (key, effective) in policy.Plugins)
        {
            if (!effective.Enabled)
            {
                continue;
            }

            var isStream = key.StartsWith(PluginPositions.Stream + ":", StringComparison.Ordinal);

            if (isStream)
            {
                streamNames.Add(effective.Name);
            }

            // 类型化 HTTP 插件已在上面的 typed 列表返回；只有其不支持 stream 时才补 stream 表单。
            if (!isStream && effective.Definition is not null)
            {
                continue;
            }

            schemaDriven.Add(new SchemaPluginResponse(
                effective.Name,
                isStream ? [PluginPositions.Stream] : effective.Positions,
                effective.MetadataSchema is not null,
                isStream,
                PluginSupport.RequiresConsumer(effective.Name),
                PluginSupport.RequiresApiKeyAuth(effective.Name),
                PluginSupport.RequiredUpstreamScheme(effective.Name),
                effective.EncryptFields,
                effective.Available,
                effective.Trusted,
                effective.Warning,
                effective.Source,
                effective.Source == PluginSources.Override,
                effective.AuthPlane,
                effective.GeneratedBy,
                effective.RequiresCredentialType));
        }

        return new DeploymentPluginCatalogResponse(
            deploymentId,
            deployment.ApisixVersion,
            deployment.PluginCatalogHash,
            deployment.PluginCatalogUpdatedAt,
            entries.Count(x => !x.Name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal)),
            streamNames.Distinct(StringComparer.Ordinal).Count(),
            typed,
            schemaDriven
                .DistinctBy(x => (x.Name, x.IsStream))
                .OrderBy(x => x.Name, StringComparer.Ordinal)
                .ToList(),
            streamNames
                .Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList(),
            PluginSupport.Rejected,
            policy.IdentityMode == GatewayIdentityModes.Cardo
                ? PluginSupport.IdentityCovered
                    .Select(x => new AuthPluginResponse(x.Name, x.CoveredBy))
                    .ToList()
                : [],
            entries
                .Where(x => !x.Name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal)
                            && !string.IsNullOrWhiteSpace(x.ConsumerSchema))
                .Select(x =>
                {
                    var schema = PluginSchemaStore.ParseSchema(x.ConsumerSchema!);
                    return new CredentialTypeResponse(
                        x.Name,
                        x.Name,
                        x.ConsumerSchema!,
                        PluginSupport.EncryptFields(x.Name, schema),
                        AuthPluginPolicy.IdentityFieldFor(x.Name));
                })
                .Where(x => x.SecretFields.Count > 0)
                .OrderBy(x => x.Type, StringComparer.Ordinal)
                .ToList());
    }

    public async Task<IReadOnlyList<PluginSchemaResponse>> GetSchemasAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);

        return policy.HttpSchemas
            .Select(x => new PluginSchemaResponse(x.Key, x.Value.ToJsonString()))
            .Concat(policy.StreamSchemas.Select(x =>
                new PluginSchemaResponse(PluginSchemaStore.StreamPrefix + x.Key, x.Value.ToJsonString())))
            .OrderBy(x => x.Name, StringComparer.Ordinal)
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
                .Append(':')
                .Append(entry.ConsumerSchema is null ? "-" : ResourceNormalizer.Hash(entry.ConsumerSchema))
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
