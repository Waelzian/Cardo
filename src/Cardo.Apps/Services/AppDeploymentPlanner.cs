using System.Text.Json;
using System.Text.RegularExpressions;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

public sealed record PreparedRevision(
    AppDeploymentRevision Revision,
    IReadOnlyList<AppDeploymentPort> Ports,
    IReadOnlyDictionary<string, string> Config,
    IReadOnlyDictionary<string, string> Secrets);

/// <summary>
/// 修订编译：参数/密钥解析、端口分配、计划模板生成。所有输入在写库前完成校验；
/// 密钥只以 Data Protection 密文进入修订，模板保留 ${param:key} 占位。
/// </summary>
public sealed partial class AppDeploymentPlanner(
    CardoDbContext db,
    AppSecretProtector protector)
{
    public PreparedRevision PrepareNew(
        AppDeployment deployment,
        AppPackageVersion version,
        AppPackageManifest manifest,
        int number,
        string reason,
        Guid? sourceRevisionId,
        IReadOnlyDictionary<string, string>? configInput,
        IReadOnlyDictionary<string, string>? secretsInput,
        IReadOnlyList<AppPortRequest>? portRequests,
        IReadOnlyDictionary<string, string>? previousConfig,
        IReadOnlyDictionary<string, string>? previousSecrets,
        IReadOnlyList<AppPortAssignment>? previousPorts,
        AppActor actor,
        DateTimeOffset now,
        IReadOnlyList<AppContainerResourceOverride>? resourceRequests = null,
        IReadOnlyList<AppContainerResourceOverride>? previousResources = null)
    {
        var (config, secrets) = ResolveParameters(
            manifest,
            configInput,
            secretsInput,
            previousConfig,
            previousSecrets);

        var assignments = ResolvePorts(manifest, portRequests, previousPorts);
        var resources = ResolveResourceOverrides(manifest, resourceRequests, previousResources);

        return Build(
            deployment,
            version,
            manifest,
            number,
            reason,
            sourceRevisionId,
            assignments,
            resources,
            config,
            secrets,
            actor,
            now);
    }

    /// <summary>回滚：完整复制历史修订的模板、配置与密文，保证结果可复现。</summary>
    public PreparedRevision PrepareRollback(
        AppDeployment deployment,
        AppDeploymentRevision source,
        AppPackageVersion version,
        AppPackageManifest manifest,
        int number,
        AppActor actor,
        DateTimeOffset now)
    {
        var config = DeserializeMap(source.ConfigJson);
        var secrets = source.SecretsCiphertext.Length == 0
            ? new Dictionary<string, string>()
            : protector.Unprotect(source.SecretsCiphertext);
        var previousPorts = PortsFromRevision(source);
        var previousResources = ResourcesFromRevision(source);

        var assignments = ResolvePorts(manifest, null, previousPorts);
        var resources = ResolveResourceOverrides(manifest, null, previousResources);

        return Build(
            deployment,
            version,
            manifest,
            number,
            AppOperationActions.Rollback,
            source.Id,
            assignments,
            resources,
            config,
            secrets,
            actor,
            now);
    }

    private PreparedRevision Build(
        AppDeployment deployment,
        AppPackageVersion version,
        AppPackageManifest manifest,
        int number,
        string reason,
        Guid? sourceRevisionId,
        IReadOnlyList<AppPortAssignment> assignments,
        IReadOnlyDictionary<string, AppPlanResources> resourceOverrides,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets,
        AppActor actor,
        DateTimeOffset now)
    {
        var revisionId = Guid.CreateVersion7();
        var runtimeKey = string.IsNullOrWhiteSpace(deployment.RuntimeKey)
            ? deployment.Id.ToString("N")[^12..]
            : deployment.RuntimeKey;
        var plan = AppPlanBuilder.Build(
            manifest,
            deployment.Id,
            deployment.EnvironmentId,
            revisionId,
            number,
            assignments,
            manifest.Metadata.Slug,
            deployment.Name,
            runtimeKey);
        ApplyResourceOverrides(plan, resourceOverrides);

        var planJson = JsonSerializer.Serialize(plan, AppPackageManifestParser.JsonOptions);
        var configJson = JsonSerializer.Serialize(config, AppPackageManifestParser.JsonOptions);
        var secretsCiphertext = protector.Protect(secrets);
        var contentHash = AppSecretProtector.Hash($"{planJson}\n{configJson}\n{secretsCiphertext}");

        var revision = new AppDeploymentRevision
        {
            Id = revisionId,
            DeploymentId = deployment.Id,
            Number = number,
            PackageVersionId = version.Id,
            PlanTemplateJson = planJson,
            ConfigJson = configJson,
            SecretsCiphertext = secretsCiphertext,
            ContentHash = contentHash,
            Reason = reason,
            SourceRevisionId = sourceRevisionId,
            CreatedByUserId = actor.Id,
            CreatedByName = actor.Name,
            CreatedAt = now,
        };

        var ports = assignments.Select(x => new AppDeploymentPort
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            NodeId = deployment.NodeId,
            Protocol = x.Protocol,
            HostPort = x.HostPort,
            ContainerName = x.ContainerName,
            PortName = x.PortName,
            ContainerPort = x.ContainerPort,
        }).ToList();

        return new PreparedRevision(revision, ports, config, secrets);
    }
}
