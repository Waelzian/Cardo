using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.Apps.Services;

/// <summary>把自由部署表单编译成 cardo.dev/v1 manifest；不访问数据库。</summary>
public static class FreeformManifestBuilder
{
    public static AppPackageManifest Build(FreeformDeploymentRequest request)
    {
        var runtime = (request.Runtime ?? string.Empty).Trim().ToLowerInvariant();
        if (runtime is not ("container" or "process"))
        {
            throw BusinessErrorException.InvalidField(
                "runtime_invalid",
                "runtime",
                "运行时只能是 container 或 process。");
        }

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length is < 2 or > 120)
        {
            throw BusinessErrorException.Invalid("invalid_name", "部署名称必须为 2-120 字符。");
        }

        var baseSlug = Slugify(name);
        if (baseSlug.Length > 60)
        {
            baseSlug = baseSlug[..60].Trim('-');
        }
        var slug = $"freeform-{baseSlug}-{Guid.NewGuid():N}"[..90];
        var manifest = new AppPackageManifest
        {
            Metadata = new AppManifestMetadata
            {
                Slug = slug,
                Name = name,
                Version = "0.1.0",
                Description = "自由部署生成",
                Vendor = "cardo",
            },
            Spec = new AppManifestSpec { Runtime = runtime },
        };

        var secrets = request.Secrets ?? new Dictionary<string, string>();
        foreach (var key in secrets.Keys)
        {
            manifest.Spec.Parameters.Add(new AppManifestParameter
            {
                Key = key,
                Label = key,
                Type = "secret",
                Required = true,
            });
        }

        var env = BuildEnv(request.Environment, secrets.Keys);

        if (runtime == "container")
        {
            var container = request.Container
                            ?? throw BusinessErrorException.InvalidField(
                                "container_missing",
                                "container",
                                "容器部署必须提供容器配置。");

            manifest.Spec.Containers.Add(new AppManifestContainer
            {
                Name = "app",
                Image = container.Image.Trim(),
                Registry = container.RegistryUsername is { Length: > 0 }
                    ? new AppManifestRegistry
                    {
                        Server = container.RegistryServer,
                        Username = container.RegistryUsername,
                        PasswordParameter = secrets.ContainsKey("registry_password")
                            ? "registry_password"
                            : null,
                    }
                    : null,
                Env = env,
                Ports = BuildPorts(request.Ports),
                Volumes = (container.Volumes ?? [])
                    .Select(x => new AppManifestVolume
                    {
                        Name = x.Name,
                        ContainerPath = x.ContainerPath,
                        ReadOnly = x.ReadOnly,
                    })
                    .ToList(),
                Binds = (container.Binds ?? [])
                    .Select(x => new AppManifestBind
                    {
                        Source = x.Source,
                        ContainerPath = x.ContainerPath,
                        ReadOnly = x.ReadOnly,
                    })
                    .ToList(),
                Files = (container.Files ?? new Dictionary<string, string>())
                    .Select(x => new AppManifestFile { Path = x.Key, Content = x.Value })
                    .ToList(),
                Resources = container.Cpus is null && container.MemoryBytes is null
                    ? null
                    : new AppManifestResources
                    {
                        Cpus = container.Cpus,
                        MemoryBytes = container.MemoryBytes,
                    },
                RestartPolicy = container.RestartPolicy,
                NetworkMode = container.NetworkMode,
                ReadOnlyRootfs = container.ReadOnlyRootfs,
                PostStart = [.. container.PostStart ?? []],
                PreStop = [.. container.PreStop ?? []],
                HealthCheck = ToHealth(container.HealthCheck),
            });
        }
        else
        {
            var process = request.Process
                          ?? throw BusinessErrorException.InvalidField(
                              "process_missing",
                              "process",
                              "原生程序部署必须提供进程配置。");

            manifest.Spec.Processes.Add(new AppManifestProcess
            {
                Name = "app",
                ArtifactUrl = process.ArtifactUrl,
                Sha256 = process.Sha256,
                Artifacts = (process.Artifacts ?? [])
                    .Select(x => new AppManifestArtifact { Arch = x.Arch, Url = x.Url, Sha256 = x.Sha256 })
                    .ToList(),
                Command = process.Command,
                Args = [.. process.Args ?? []],
                WorkingDir = process.WorkingDir,
                User = process.User,
                Env = env,
                Ports = BuildPorts(request.Ports),
                RestartPolicy = "always",
                EnableOnBoot = process.EnableOnBoot ?? true,
                KillSignal = process.KillSignal,
                TimeoutStopSeconds = process.TimeoutStopSeconds ?? 20,
                RestartDelaySeconds = process.RestartDelaySeconds ?? 5,
                After = SplitUnits(process.After),
                Requires = SplitUnits(process.Requires),
                ExecReload = process.ExecReload,
                CpuQuota = process.CpuQuota,
                MemoryMax = process.MemoryMax,
                MemoryHigh = process.MemoryHigh,
                TasksMax = process.TasksMax,
                LimitNOFILE = process.LimitNOFILE,
                NoNewPrivileges = process.NoNewPrivileges ?? false,
                ProtectSystem = process.ProtectSystem,
                ReadWritePaths = [.. process.ReadWritePaths ?? []],
                DataDirs = [.. process.DataDirs ?? []],
                LogMode = process.LogMode ?? "journal",
                LogMaxSizeMB = process.LogMaxSizeMB ?? 50,
                LogMaxFiles = process.LogMaxFiles ?? 3,
                HealthCheck = ToHealth(process.HealthCheck),
            });
        }

        return manifest;
    }

    private static List<AppManifestEnv> BuildEnv(
        IReadOnlyDictionary<string, string>? environment,
        IEnumerable<string> secretKeys)
    {
        var env = new List<AppManifestEnv>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (key, value) in environment ?? new Dictionary<string, string>())
        {
            if (seen.Add(key))
            {
                env.Add(new AppManifestEnv { Name = key, Value = value });
            }
        }

        // secret 参数以 fromParameter 占位；部署时经 Data Protection 加密存储。
        foreach (var key in secretKeys)
        {
            if (seen.Add(key))
            {
                env.Add(new AppManifestEnv { Name = key.ToUpperInvariant(), FromParameter = key });
            }
        }

        return env;
    }

    private static List<AppManifestPort> BuildPorts(IReadOnlyList<FreeformPort>? ports)
        => (ports ?? [])
            .Select(x => new AppManifestPort
            {
                Name = x.PortName,
                ContainerPort = x.ContainerPort,
                Protocol = x.Protocol,
                DefaultHostPort = x.HostPort,
            })
            .ToList();

    private static AppManifestHealthCheck? ToHealth(FreeformHealthCheck? health)
        => health is null
            ? null
            : new AppManifestHealthCheck
            {
                Type = string.IsNullOrWhiteSpace(health.Type) ? "command" : health.Type,
                Command = [.. health.Command ?? []],
                Url = health.Url,
                Port = health.Port,
                IntervalSeconds = health.IntervalSeconds,
                TimeoutSeconds = health.TimeoutSeconds,
                Retries = health.Retries,
            };

    private static List<string> SplitUnits(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

    private static string Slugify(string value)
    {
        var chars = value.Trim().ToLowerInvariant()
            .Select(x => char.IsAsciiLetterOrDigit(x) ? x : '-')
            .ToArray();
        var slug = new string(chars).Trim('-');
        while (slug.Contains("--", StringComparison.Ordinal))
        {
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        }
        return slug.Length == 0 ? "app" : slug;
    }
}
