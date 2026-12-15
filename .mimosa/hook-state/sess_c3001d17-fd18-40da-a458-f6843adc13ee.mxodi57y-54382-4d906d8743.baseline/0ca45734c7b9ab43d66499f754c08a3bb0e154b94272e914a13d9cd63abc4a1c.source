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
public sealed class AppDeploymentPlanner(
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
        DateTimeOffset now)
    {
        var (config, secrets) = ResolveParameters(
            manifest,
            configInput,
            secretsInput,
            previousConfig,
            previousSecrets);

        var assignments = ResolvePorts(manifest, portRequests, previousPorts);

        return Build(
            deployment,
            version,
            manifest,
            number,
            reason,
            sourceRevisionId,
            assignments,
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

        var assignments = ResolvePorts(manifest, null, previousPorts);

        return Build(
            deployment,
            version,
            manifest,
            number,
            AppOperationActions.Rollback,
            source.Id,
            assignments,
            config,
            secrets,
            actor,
            now);
    }

    public async Task EnsurePortsAvailableAsync(
        Guid nodeId,
        IReadOnlyList<AppDeploymentPort> ports,
        Guid? excludeDeploymentId,
        CancellationToken cancellationToken)
    {
        if (ports.Count == 0)
        {
            return;
        }

        var keys = ports.Select(x => (x.Protocol, x.HostPort)).ToHashSet();
        var rows = await db.AppDeploymentPorts
            .AsNoTracking()
            .Where(x => x.NodeId == nodeId)
            .Where(x => excludeDeploymentId == null || x.DeploymentId != excludeDeploymentId)
            .ToListAsync(cancellationToken);

        var conflicts = rows
            .Where(x => keys.Contains((x.Protocol, x.HostPort)))
            .Select(x => $"{x.Protocol}/{x.HostPort}")
            .Distinct()
            .ToList();

        if (conflicts.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "port_conflict",
                $"节点端口已被占用：{string.Join('、', conflicts)}。",
                new Dictionary<string, object?> { ["ports"] = conflicts });
        }
    }

    public async Task EnsureDependenciesAsync(
        AppPackageManifest manifest,
        Guid nodeId,
        Guid packageId,
        CancellationToken cancellationToken)
    {
        if (manifest.Spec.DependsOn.Count == 0)
        {
            return;
        }

        var running = await db.AppDeployments
            .AsNoTracking()
            .Where(x => x.NodeId == nodeId
                        && x.DeletedAt == null
                        && x.Status == AppDeploymentStatuses.Running
                        && x.PackageId != packageId)
            .Join(
                db.AppPackages.AsNoTracking(),
                d => d.PackageId,
                p => p.Id,
                (d, p) => p.Slug)
            .ToListAsync(cancellationToken);

        var missing = manifest.Spec.DependsOn
            .Where(x => !running.Contains(x, StringComparer.Ordinal))
            .ToList();

        if (missing.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "dependency_not_running",
                $"同节点缺少运行中的依赖：{string.Join('、', missing)}。",
                new Dictionary<string, object?> { ["missing"] = missing });
        }
    }

    public async Task EnsureNotRequiredAsync(
        AppDeployment deployment,
        string packageSlug,
        CancellationToken cancellationToken)
    {
        var peers = await db.AppDeployments
            .AsNoTracking()
            .Where(x => x.NodeId == deployment.NodeId
                        && x.Id != deployment.Id
                        && x.DeletedAt == null
                        && x.Status == AppDeploymentStatuses.Running)
            .ToListAsync(cancellationToken);

        foreach (var peer in peers)
        {
            var peerVersion = await CurrentVersionAsync(peer.PackageId, cancellationToken);
            if (peerVersion is null)
            {
                continue;
            }

            var peerManifest = AppPackageManifestParser.Parse(peerVersion.ManifestJson);
            if (peerManifest.Spec.DependsOn.Contains(packageSlug, StringComparer.Ordinal))
            {
                throw BusinessErrorException.Conflict(
                    "dependency_in_use",
                    $"应用部署 {peer.Name} 仍依赖 {packageSlug}；请先停止或删除依赖方。");
            }
        }
    }

    public static IReadOnlyList<AppPortAssignment> PortsFromRevision(AppDeploymentRevision revision)
    {
        var plan = JsonSerializer.Deserialize<AppPlan>(
                       revision.PlanTemplateJson, AppPackageManifestParser.JsonOptions)
                   ?? throw new InvalidOperationException("部署计划模板为空。");

        return plan.Containers
            .SelectMany(container => container.Ports.Select(port => new AppPortAssignment(
                container.Alias,
                port.Name,
                port.ContainerPort,
                port.Protocol,
                port.HostPort)))
            .Concat(plan.Processes
                .SelectMany(process => process.Ports.Select(port => new AppPortAssignment(
                    process.Alias,
                    port.Name,
                    port.ContainerPort,
                    port.Protocol,
                    port.HostPort))))
            .ToList();
    }

    public static IReadOnlyDictionary<string, string> DeserializeMap(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, string>();
        }

        return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
               ?? new Dictionary<string, string>();
    }

    public IReadOnlyDictionary<string, string> UnprotectSecrets(string ciphertext)
        => protector.Unprotect(ciphertext);

    private PreparedRevision Build(
        AppDeployment deployment,
        AppPackageVersion version,
        AppPackageManifest manifest,
        int number,
        string reason,
        Guid? sourceRevisionId,
        IReadOnlyList<AppPortAssignment> assignments,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets,
        AppActor actor,
        DateTimeOffset now)
    {
        var revisionId = Guid.CreateVersion7();
        var plan = AppPlanBuilder.Build(
            manifest,
            deployment.Id,
            revisionId,
            number,
            assignments,
            manifest.Metadata.Slug,
            deployment.Name);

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

    private (Dictionary<string, string> Config, Dictionary<string, string> Secrets) ResolveParameters(
        AppPackageManifest manifest,
        IReadOnlyDictionary<string, string>? configInput,
        IReadOnlyDictionary<string, string>? secretsInput,
        IReadOnlyDictionary<string, string>? previousConfig,
        IReadOnlyDictionary<string, string>? previousSecrets)
    {
        var errors = new Dictionary<string, string[]>();
        var config = new Dictionary<string, string>(StringComparer.Ordinal);
        var secrets = new Dictionary<string, string>(StringComparer.Ordinal);
        var known = manifest.Spec.Parameters.ToDictionary(x => x.Key, StringComparer.Ordinal);

        foreach (var key in configInput?.Keys ?? [])
        {
            if (!known.TryGetValue(key, out var parameter) || parameter.Type == "secret")
            {
                errors[$"config.{key}"] = ["未定义的参数，或该参数应放在 secrets 中。"];
            }
        }

        foreach (var key in secretsInput?.Keys ?? [])
        {
            if (!known.TryGetValue(key, out var parameter) || parameter.Type != "secret")
            {
                errors[$"secrets.{key}"] = ["未定义的 secret 参数。"];
            }
        }

        foreach (var parameter in manifest.Spec.Parameters)
        {
            var isSecret = parameter.Type == "secret";
            var source = isSecret ? secretsInput : configInput;
            var previous = isSecret ? previousSecrets : previousConfig;
            string? value = null;

            if (source is not null && source.TryGetValue(parameter.Key, out var provided))
            {
                value = provided;
            }
            else if (previous is not null && previous.TryGetValue(parameter.Key, out var carried))
            {
                value = carried;
            }
            else
            {
                value = parameter.Default;
            }

            if (string.IsNullOrEmpty(value))
            {
                if (parameter.Required)
                {
                    errors[$"{(isSecret ? "secrets" : "config")}.{parameter.Key}"] =
                        [$"参数 {parameter.Label} 必填。"];
                }

                continue;
            }

            if (parameter.Type == "int" && !int.TryParse(value, out _))
            {
                errors[$"config.{parameter.Key}"] = [$"参数 {parameter.Label} 必须是整数。"];
                continue;
            }

            if (parameter.Type == "bool" && !bool.TryParse(value, out _))
            {
                errors[$"config.{parameter.Key}"] = [$"参数 {parameter.Label} 必须是 true/false。"];
                continue;
            }

            if (parameter.Pattern is { Length: > 0 } pattern
                && !Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            {
                errors[$"config.{parameter.Key}"] = [$"参数 {parameter.Label} 不符合格式要求。"];
                continue;
            }

            (isSecret ? secrets : config)[parameter.Key] = value;
        }

        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                "parameter_invalid",
                "应用参数校验失败。",
                errors);
        }

        return (config, secrets);
    }

    private IReadOnlyList<AppPortAssignment> ResolvePorts(
        AppPackageManifest manifest,
        IReadOnlyList<AppPortRequest>? requests,
        IReadOnlyList<AppPortAssignment>? previous)
    {
        var errors = new Dictionary<string, string[]>();
        var assignments = new List<AppPortAssignment>();
        var requested = (requests ?? [])
            .GroupBy(x => (x.ContainerName, x.PortName))
            .ToDictionary(x => x.Key, x => x.First());
        var previousMap = (previous ?? [])
            .GroupBy(x => (x.ContainerName, x.PortName))
            .ToDictionary(x => x.Key, x => x.First());

        foreach (var (componentName, port) in EnumeratePorts(manifest))
        {
            var key = (componentName, port.Name);
            int hostPort;
            if (requests is not null || previous is null)
            {
                if (requested.TryGetValue(key, out var request))
                {
                    hostPort = request.HostPort;
                }
                else if (port.DefaultHostPort is { } fallback)
                {
                    hostPort = fallback;
                }
                else
                {
                    errors[$"ports.{componentName}.{port.Name}"] = ["必须指定 host 端口。"];
                    continue;
                }
            }
            else if (previousMap.TryGetValue(key, out var carried))
            {
                hostPort = carried.HostPort;
            }
            else
            {
                errors[$"ports.{componentName}.{port.Name}"] = ["上一个修订没有该端口，必须重新指定。"];
                continue;
            }

            if (hostPort is < 1 or > 65535)
            {
                errors[$"ports.{componentName}.{port.Name}"] = ["host 端口必须在 1-65535。"];
                continue;
            }

            assignments.Add(new AppPortAssignment(
                componentName,
                port.Name,
                port.ContainerPort,
                port.Protocol,
                hostPort));
        }

        foreach (var request in requested.Keys)
        {
            var exists = EnumeratePorts(manifest).Any(x =>
                string.Equals(x.Name, request.ContainerName, StringComparison.Ordinal)
                && string.Equals(x.Port.Name, request.PortName, StringComparison.Ordinal));
            if (!exists)
            {
                errors[$"ports.{request.ContainerName}.{request.PortName}"] = ["manifest 中没有该端口。"];
            }
        }

        var duplicates = assignments
            .GroupBy(x => (x.Protocol, x.HostPort))
            .Where(x => x.Count() > 1)
            .Select(x => $"{x.Key.Protocol}/{x.Key.HostPort}")
            .ToList();
        foreach (var duplicate in duplicates)
        {
            errors[$"ports.{duplicate}"] = ["同一部署内 host 端口重复。"];
        }

        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                "port_invalid",
                "应用端口分配校验失败。",
                errors);
        }

        return assignments;
    }

    private static IEnumerable<(string Name, AppManifestPort Port)> EnumeratePorts(
        AppPackageManifest manifest)
    {
        foreach (var container in manifest.Spec.Containers)
        {
            foreach (var port in container.Ports)
            {
                yield return (container.Name, port);
            }
        }

        foreach (var process in manifest.Spec.Processes)
        {
            foreach (var port in process.Ports)
            {
                yield return (process.Name, port);
            }
        }
    }

    private async Task<AppPackageVersion?> CurrentVersionAsync(
        Guid packageId,
        CancellationToken cancellationToken)
    {
        var package = await db.AppPackages
            .AsNoTracking()
            .Where(x => x.Id == packageId && x.DeletedAt == null)
            .Select(x => new { x.CurrentVersionId })
            .FirstOrDefaultAsync(cancellationToken);

        return package?.CurrentVersionId is null
            ? null
            : await db.AppPackageVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == package.CurrentVersionId, cancellationToken);
    }
}
