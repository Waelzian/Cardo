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

public sealed partial class PluginCatalogService
{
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
