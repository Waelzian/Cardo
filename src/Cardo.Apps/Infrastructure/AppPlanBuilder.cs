using System.Security.Cryptography;
using System.Text;

namespace Cardo.Apps.Infrastructure;

/// <summary>把 manifest 编译成计划模板；参数保留占位，由 <see cref="AppPlanRenderer"/> 下发前替换。</summary>
public static class AppPlanBuilder
{
    public static AppPlan Build(
        AppPackageManifest manifest,
        Guid deploymentId,
        Guid environmentId,
        Guid revisionId,
        int revisionNumber,
        IReadOnlyList<AppPortAssignment> ports,
        string packageSlug,
        string deploymentName,
        string runtimeKey)
    {
        var shortId = runtimeKey;
        var plan = new AppPlan
        {
            DeploymentId = deploymentId,
            RevisionId = revisionId,
            RevisionNumber = revisionNumber,
            Runtime = manifest.Spec.Runtime,
            Network = $"cardo-app-{shortId}",
            Hooks = new AppPlanHooks
            {
                PostStart = [.. manifest.Spec.Hooks.PostStart],
                PreStop = [.. manifest.Spec.Hooks.PreStop],
            },
        };

        foreach (var container in manifest.Spec.Containers)
        {
            plan.Containers.Add(BuildContainer(
                container,
                deploymentId,
                environmentId,
                revisionId,
                revisionNumber,
                packageSlug,
                deploymentName,
                shortId,
                ports));
        }

        foreach (var process in manifest.Spec.Processes)
        {
            plan.Processes.Add(BuildProcess(
                process,
                deploymentId,
                environmentId,
                revisionId,
                revisionNumber,
                packageSlug,
                shortId,
                ports));
        }

        return plan;
    }

    private static AppPlanContainer BuildContainer(
        AppManifestContainer container,
        Guid deploymentId,
        Guid environmentId,
        Guid revisionId,
        int revisionNumber,
        string packageSlug,
        string deploymentName,
        string shortId,
        IReadOnlyList<AppPortAssignment> ports)
    {
        var assigned = ports
            .Where(x => string.Equals(x.ContainerName, container.Name, StringComparison.Ordinal))
            .ToList();

        return new AppPlanContainer
        {
            Name = $"cardo-app-{shortId}-{container.Name}",
            Alias = container.Name,
            SharedAlias = BuildSharedAlias(deploymentName, container.Name, shortId),
            Image = container.Image,
            Registry = container.Registry is null
                ? null
                : new AppPlanRegistry
                {
                    Server = container.Registry.Server,
                    Username = container.Registry.Username,
                    Password = container.Registry.PasswordParameter is { Length: > 0 } key
                        ? $"${{param:{key}}}"
                        : null,
                },
            Command = [.. container.Command],
            Args = [.. container.Args],
            Env = container.Env.ToDictionary(x => x.Name, x => x.Value ?? string.Empty, StringComparer.Ordinal),
            Ports = assigned.Select(ToPort).ToList(),
            Mounts = container.Volumes
                .Select(x => new AppPlanMount
                {
                    Volume = $"cardo-app-{shortId}-{x.Name}",
                    ContainerPath = x.ContainerPath,
                    ReadOnly = x.ReadOnly,
                })
                .ToList(),
            Binds = container.Binds
                .Select(x => new AppPlanBind
                {
                    Source = x.Source,
                    ContainerPath = x.ContainerPath,
                    ReadOnly = x.ReadOnly,
                })
                .ToList(),
            Files = container.Files
                .Select(x => new AppPlanFile
                {
                    ContainerPath = x.Path,
                    Content = x.Content,
                    Mode = x.Mode,
                    Writable = x.Writable,
                })
                .ToList(),
            Resources = container.Resources is null
                ? null
                : new AppPlanResources
                {
                    Cpus = container.Resources.Cpus,
                    MemoryBytes = container.Resources.MemoryBytes,
                },
            RestartPolicy = container.RestartPolicy,
            NetworkMode = container.NetworkMode,
            Networks = [.. container.Networks],
            ExtraHosts = [.. container.ExtraHosts],
            ShmSizeBytes = container.ShmSizeBytes,
            Ulimits = container.Ulimits
                .Select(x => new AppPlanUlimit { Name = x.Name, Soft = x.Soft, Hard = x.Hard })
                .ToList(),
            ReadOnlyRootfs = container.ReadOnlyRootfs,
            PostStart = [.. container.PostStart],
            PreStop = [.. container.PreStop],
            HealthCheck = ToHealthCheck(container.HealthCheck),
            Labels = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["cardo.env"] = environmentId.ToString(),
                ["cardo.app.deployment"] = deploymentId.ToString(),
                ["cardo.app.revision"] = revisionId.ToString(),
                ["cardo.app.revision_number"] = revisionNumber.ToString(),
                ["cardo.app.package"] = packageSlug,
                ["cardo.app.container"] = container.Name,
            },
        };
    }

    private static AppPlanProcess BuildProcess(
        AppManifestProcess process,
        Guid deploymentId,
        Guid environmentId,
        Guid revisionId,
        int revisionNumber,
        string packageSlug,
        string shortId,
        IReadOnlyList<AppPortAssignment> ports)
    {
        var unit = $"cardo-app-{shortId}-{process.Name}";
        var assigned = ports
            .Where(x => string.Equals(x.ContainerName, process.Name, StringComparison.Ordinal))
            .ToList();

        return new AppPlanProcess
        {
            Name = unit,
            Alias = process.Name,
            Unit = unit,
            ArtifactUrl = process.ArtifactUrl,
            Sha256 = process.Sha256,
            Artifacts = process.Artifacts
                .Select(x => new AppPlanArtifact { Arch = x.Arch, Url = x.Url, Sha256 = x.Sha256 })
                .ToList(),
            Command = process.Command,
            Args = [.. process.Args],
            WorkingDir = process.WorkingDir,
            User = process.User,
            Env = process.Env.ToDictionary(x => x.Name, x => x.Value ?? string.Empty, StringComparer.Ordinal),
            Ports = assigned.Select(ToPort).ToList(),
            Files = process.Files
                .Select(x => new AppPlanProcessFile
                {
                    Path = x.Path,
                    Content = x.Content,
                    Mode = x.Mode,
                })
                .ToList(),
            RestartPolicy = process.RestartPolicy,
            EnableOnBoot = process.EnableOnBoot,
            KillSignal = process.KillSignal,
            TimeoutStopSeconds = process.TimeoutStopSeconds,
            RestartDelaySeconds = process.RestartDelaySeconds,
            After = [.. process.After],
            Requires = [.. process.Requires],
            ExecReload = process.ExecReload,
            CpuQuota = process.CpuQuota,
            MemoryMax = process.MemoryMax,
            MemoryHigh = process.MemoryHigh,
            TasksMax = process.TasksMax,
            LimitNOFILE = process.LimitNOFILE,
            NoNewPrivileges = process.NoNewPrivileges,
            ProtectSystem = process.ProtectSystem,
            ReadWritePaths = [.. process.ReadWritePaths],
            DataDirs = [.. process.DataDirs],
            LogMode = process.LogMode,
            LogMaxSizeMB = process.LogMaxSizeMB,
            LogMaxFiles = process.LogMaxFiles,
            HealthCheck = ToHealthCheck(process.HealthCheck),
            Labels = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["cardo.env"] = environmentId.ToString(),
                ["cardo.app.deployment"] = deploymentId.ToString(),
                ["cardo.app.revision"] = revisionId.ToString(),
                ["cardo.app.revision_number"] = revisionNumber.ToString(),
                ["cardo.app.package"] = packageSlug,
                ["cardo.app.process"] = process.Name,
            },
        };
    }

    private static AppPlanPort ToPort(AppPortAssignment assignment) => new()
    {
        Name = assignment.PortName,
        ContainerPort = assignment.ContainerPort,
        HostPort = assignment.HostPort,
        HostIp = assignment.HostIp,
        Protocol = assignment.Protocol,
    };

    private static AppPlanHealthCheck? ToHealthCheck(AppManifestHealthCheck? health)
        => health is null
            ? null
            : new AppPlanHealthCheck
            {
                Type = health.Type,
                Command = [.. health.Command],
                Url = health.Url,
                Port = health.Port,
                IntervalSeconds = health.IntervalSeconds,
                TimeoutSeconds = health.TimeoutSeconds,
                Retries = health.Retries,
                StartPeriodSeconds = health.StartPeriodSeconds,
            };

    private static string BuildSharedAlias(string deploymentName, string containerName, string runtimeKey)
    {
        var sanitized = Sanitize(deploymentName);
        if (sanitized.Length == 0)
        {
            sanitized = "app";
        }

        var suffix = "-" + runtimeKey[^Math.Min(8, runtimeKey.Length)..];
        var budget = 63 - suffix.Length;
        var baseName = $"{sanitized}-{containerName}";
        if (baseName.Length > budget)
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(baseName)))
                .ToLowerInvariant()[..4];
            var keep = Math.Max(1, budget - hash.Length - 1);
            baseName = baseName[..keep].TrimEnd('-') + "-" + hash;
        }

        if (baseName.Length == 0)
        {
            baseName = "app";
        }

        return baseName + suffix;
    }

    private static string Sanitize(string value)
    {
        var chars = value.Trim().ToLowerInvariant()
            .Select(x => char.IsAsciiLetterOrDigit(x) || x == '-' ? x : '-')
            .ToArray();
        var sanitized = new string(chars);
        while (sanitized.Contains("--", StringComparison.Ordinal))
        {
            sanitized = sanitized.Replace("--", "-", StringComparison.Ordinal);
        }

        return sanitized.Trim('-');
    }
}
