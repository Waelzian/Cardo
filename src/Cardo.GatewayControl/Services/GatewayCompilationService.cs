using System.Security.Cryptography;
using Cardo.Certificates.Abstractions;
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
    ICertificateQuery certificates,
    GatewaySecretProtector protector,
    IEnvironmentContext envContext,
    IOptions<CardoAuthOptions> options,
    IOptions<GatewayLogOptions> logOptions,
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

        var scoped = envContext.IsResolved;
        var targetEnvId = envContext.EnvironmentId;
        var includeGlobal = !scoped || envContext.IsPlatformAdmin;

        var applications = await db.GatewayApplications
            .Where(x => x.DeploymentId == deploymentId && (!scoped || x.EnvironmentId == targetEnvId))
            .ToListAsync(cancellationToken);

        var routes = await db.GatewayRoutes
            .Where(x => x.DeploymentId == deploymentId && (!scoped || x.EnvironmentId == targetEnvId))
            .ToListAsync(cancellationToken);

        var routeIds = routes.Select(x => x.Id).ToHashSet();
        var bindings = await db.GatewayRouteConsumerBindings
            .Where(x => db.GatewayRoutes.Any(
                r => r.Id == x.RouteId && r.DeploymentId == deploymentId && (!scoped || r.EnvironmentId == targetEnvId)))
            .ToListAsync(cancellationToken);

        var clusters = await db.GatewayUpstreamClusters
            .Include(x => x.Destinations)
            .Where(x => x.DeploymentId == deploymentId && (!scoped || x.EnvironmentId == targetEnvId))
            .ToListAsync(cancellationToken);

        var certificateBindings = await db.GatewayCertificateBindings
            .Where(x => x.DeploymentId == deploymentId && (!scoped || x.EnvironmentId == targetEnvId))
            .ToListAsync(cancellationToken);

        var consumers = await db.GatewayConsumers
            .Where(x => x.DeploymentId == deploymentId && (!scoped || x.EnvironmentId == targetEnvId))
            .ToListAsync(cancellationToken);

        var consumerGroups = await db.GatewayConsumerGroups
            .Where(x => x.DeploymentId == deploymentId && (!scoped || x.EnvironmentId == targetEnvId))
            .ToListAsync(cancellationToken);

        var credentials = await db.GatewayConsumerCredentials
            .Include(x => x.Secrets)
            .Where(x => db.GatewayConsumers.Any(
                c => c.Id == x.ConsumerId && c.DeploymentId == deploymentId && (!scoped || c.EnvironmentId == targetEnvId)))
            .ToListAsync(cancellationToken);

        var globalPlugins = includeGlobal
            ? await db.GatewayGlobalPlugins.FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken)
            : null;

        var pluginMetadata = includeGlobal
            ? await db.GatewayPluginMetadata
                .Where(x => x.DeploymentId == deploymentId)
                .OrderBy(x => x.PluginName)
                .ToListAsync(cancellationToken)
            : [];

        var resources = (await catalog.ListAsync(cancellationToken))
            .ToDictionary(x => x.Identifier, x => x, StringComparer.Ordinal);

        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);
        var pluginSchemas = new PluginSchemaSet(policy.HttpSchemas, policy.StreamSchemas);
        var metadataSchemas = policy.MetadataSchemas;

        var certificateIds = certificateBindings
            .Select(x => x.CertificateId)
            .Distinct()
            .ToList();
        var certificateDescriptors = await certificates.FindManyAsync(certificateIds, cancellationToken);
        var materialsByCertificate = await certificates.GetMaterialsAsync(certificateIds, cancellationToken);
        var certificateMaterials = new Dictionary<Guid, IReadOnlyList<CertificatePairMaterial>>();

        foreach (var binding in certificateBindings)
        {
            certificateMaterials[binding.Id] = materialsByCertificate
                .GetValueOrDefault(binding.CertificateId) ?? [];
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

        var resourcePatches = includeGlobal
            ? await db.GatewayResourcePatches
                .AsNoTracking()
                .Where(x => x.DeploymentId == deploymentId)
                .ToListAsync(cancellationToken)
            : [];

        var nativeResources = includeGlobal
            ? await db.GatewayNativeResources
                .Include(x => x.Secrets)
                .AsNoTracking()
                .Where(x => x.DeploymentId == deploymentId)
                .ToListAsync(cancellationToken)
            : [];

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

        var envCompiled = compiler.Compile(new GatewayCompileInput(
            deploymentId,
            deployment.Name,
            deployment.IdentityMode,
            deployment.UnsafePluginsEnabled,
            deployment.CertificatePushEnabled,
            options.Value,
            logOptions.Value,
            applications,
            routes,
            bindings,
            clusters,
            certificateBindings,
            certificateDescriptors,
            certificateMaterials,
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

        return scoped
            ? await GatewayScopedCompilationHelper.MergeWithAppliedAsync(
                db,
                protector,
                deployment.AppliedReleaseId,
                targetEnvId,
                includeGlobal,
                envCompiled,
                cancellationToken)
            : envCompiled;
    }
}
