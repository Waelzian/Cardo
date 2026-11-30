using System.Security.Cryptography;
using Cardo.Data;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>读取部署草稿并编译；变更集、预检与发布共用同一编译入口。</summary>
public sealed class GatewayCompilationService(
    CardoDbContext db,
    IResourceCatalog catalog,
    GatewayCompiler compiler,
    PluginPolicyService pluginPolicies,
    GatewaySecretProtector protector,
    IOptions<IdentityEdgeOptions> options,
    IClock clock)
{
    public async Task<CompiledGateway> CompileAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(
                                 x => x.Id == deploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var applications = await db.GatewayApplications
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var routes = await db.GatewayRoutes
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var bindings = await db.GatewayRouteConsumerBindings
            .Where(x => db.GatewayRoutes.Any(r => r.Id == x.RouteId && r.DeploymentId == deploymentId))
            .ToListAsync(cancellationToken);

        var clusters = await db.GatewayUpstreamClusters
            .Include(x => x.Destinations)
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var certificates = await db.GatewayCertificates
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var consumers = await db.GatewayConsumers
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var consumerGroups = await db.GatewayConsumerGroups
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var credentials = await db.GatewayConsumerCredentials
            .Include(x => x.Secrets)
            .Where(x => db.GatewayConsumers.Any(c => c.Id == x.ConsumerId && c.DeploymentId == deploymentId))
            .ToListAsync(cancellationToken);

        var globalPlugins = await db.GatewayGlobalPlugins
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        var pluginMetadata = await db.GatewayPluginMetadata
            .Where(x => x.DeploymentId == deploymentId)
            .OrderBy(x => x.PluginName)
            .ToListAsync(cancellationToken);

        var resources = (await catalog.ListAsync(cancellationToken))
            .ToDictionary(x => x.Identifier, x => x, StringComparer.Ordinal);

        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);
        var pluginSchemas = new PluginSchemaSet(policy.HttpSchemas, policy.StreamSchemas);
        var metadataSchemas = policy.MetadataSchemas;

        var certificatePairs = new Dictionary<Guid, IReadOnlyList<CertificatePair>>();

        foreach (var certificate in certificates)
        {
            var pairs = new List<CertificatePair>();

            foreach (var material in CertificateMaterialJson.Parse(certificate.Pairs))
            {
                try
                {
                    pairs.Add(new CertificatePair(
                        material.Cert,
                        protector.UnprotectCertificateKey(material.KeyCiphertext)));
                }
                catch (CryptographicException)
                {
                    throw BusinessErrorException.Conflict(
                        "certificate_key_unreadable",
                        $"证书 {certificate.Name} 的私钥无法解密；请检查 Data Protection 密钥环或重新上传证书。");
                }
            }

            certificatePairs[certificate.Id] = pairs;
        }

        var credentialSecrets = new Dictionary<Guid, IReadOnlyDictionary<string, string>>();

        foreach (var credential in credentials)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var secret in credential.Secrets)
            {
                try
                {
                    values[secret.FieldPath] = protector.UnprotectCredentialKey(secret.Ciphertext);
                }
                catch (CryptographicException)
                {
                    throw BusinessErrorException.Conflict(
                        "credential_key_unreadable",
                        $"凭据 {credential.Name ?? credential.Id.ToString()} 的密钥字段 {secret.FieldPath} 无法解密；请撤销并重新签发。");
                }
            }

            credentialSecrets[credential.Id] = values;
        }

        var pluginSecrets = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var secret in await db.GatewayPluginSecrets
                     .Where(x => x.DeploymentId == deploymentId)
                     .ToListAsync(cancellationToken))
        {
            try
            {
                pluginSecrets[$"{secret.OwnerKind}:{secret.OwnerId}:{secret.FieldPath}"] =
                    protector.UnprotectPluginSecret(secret.Ciphertext);
            }
            catch (CryptographicException)
            {
                throw BusinessErrorException.Conflict(
                    "plugin_secret_unreadable",
                    $"插件密钥 {secret.FieldPath} 无法解密；请重新填写该字段。");
            }
        }

        var resourcePatches = await db.GatewayResourcePatches
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var nativeResources = await db.GatewayNativeResources
            .Include(x => x.Secrets)
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var nativeSecrets = new Dictionary<Guid, IReadOnlyList<NativeSecretValue>>();

        foreach (var native in nativeResources)
        {
            var values = new List<NativeSecretValue>();

            foreach (var secret in native.Secrets)
            {
                try
                {
                    values.Add(new NativeSecretValue(
                        secret.FieldPath,
                        protector.UnprotectPluginSecret(secret.Ciphertext)));
                }
                catch (CryptographicException)
                {
                    throw BusinessErrorException.Conflict(
                        "native_secret_unreadable",
                        $"原生资源 {native.Kind} {native.ResourceId} 的密钥 {secret.FieldPath} 无法解密；请重新填写该字段。");
                }
            }

            nativeSecrets[native.Id] = values;
        }

        return compiler.Compile(new GatewayCompileInput(
            deploymentId,
            deployment.IdentityMode,
            deployment.UnsafePluginsEnabled,
            options.Value.AuthorizeUrl,
            options.Value.EdgeSharedKey,
            applications,
            routes,
            bindings,
            clusters,
            certificates,
            certificatePairs,
            consumers,
            consumerGroups,
            credentials,
            credentialSecrets,
            globalPlugins,
            pluginMetadata,
            metadataSchemas,
            resources,
            pluginSchemas.Http,
            pluginSchemas.Stream,
            pluginSecrets,
            policy,
            deployment.NativeResourcesEnabled,
            resourcePatches,
            nativeResources,
            nativeSecrets,
            clock.UtcNow));
    }
}
