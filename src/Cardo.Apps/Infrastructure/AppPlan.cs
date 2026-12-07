using System.Text.Json.Serialization;

namespace Cardo.Apps.Infrastructure;

/// <summary>
/// 下发给 Node Agent 的运行时计划。存储在修订里的模板只含 <c>${param:key}</c> 占位；
/// 下发前渲染成具体值，明文不落库。
/// </summary>
public sealed class AppPlan
{
    public string ApiVersion { get; set; } = "cardo.dev/plan/v1";

    public Guid DeploymentId { get; set; }

    public Guid RevisionId { get; set; }

    public int RevisionNumber { get; set; }

    public string Action { get; set; } = "apply";

    /// <summary>运行时：container 或 process；决定 agent 选择哪个执行器。</summary>
    public string Runtime { get; set; } = "container";

    public string Network { get; set; } = string.Empty;

    public List<AppPlanContainer> Containers { get; set; } = [];

    public List<AppPlanProcess> Processes { get; set; } = [];

    public AppPlanHooks Hooks { get; set; } = new();
}

/// <summary>原生程序运行计划：制品、启动命令、工作目录与守护信息。</summary>
public sealed class AppPlanProcess
{
    public string Name { get; set; } = string.Empty;

    public string Alias { get; set; } = string.Empty;

    /// <summary>systemd unit 名或 Windows 服务名。</summary>
    public string Unit { get; set; } = string.Empty;

    public string? ArtifactUrl { get; set; }

    public string? Sha256 { get; set; }

    public string Command { get; set; } = string.Empty;

    public List<string> Args { get; set; } = [];

    public string? WorkingDir { get; set; }

    public string? User { get; set; }

    public Dictionary<string, string> Env { get; set; } = new(StringComparer.Ordinal);

    public List<AppPlanPort> Ports { get; set; } = [];

    public List<AppPlanProcessFile> Files { get; set; } = [];

    public string RestartPolicy { get; set; } = "always";

    public AppPlanHealthCheck? HealthCheck { get; set; }

    public Dictionary<string, string> Labels { get; set; } = new(StringComparer.Ordinal);
}

public sealed class AppPlanProcessFile
{
    public string Path { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    /// <summary>八进制权限。</summary>
    public int Mode { get; set; } = 0x1A4;
}

public sealed class AppPlanContainer
{
    public string Name { get; set; } = string.Empty;

    /// <summary>部署网络内的稳定别名（manifest 容器名），用于同包容器互相解析。</summary>
    public string Alias { get; set; } = string.Empty;

    /// <summary>节点共享应用网络上的稳定别名，用于跨应用连接（部署名-容器名）。</summary>
    public string SharedAlias { get; set; } = string.Empty;

    public string Image { get; set; } = string.Empty;

    public List<string> Command { get; set; } = [];

    public List<string> Args { get; set; } = [];

    public Dictionary<string, string> Env { get; set; } = new(StringComparer.Ordinal);

    public List<AppPlanPort> Ports { get; set; } = [];

    public List<AppPlanMount> Mounts { get; set; } = [];

    public List<AppPlanFile> Files { get; set; } = [];

    public AppPlanResources? Resources { get; set; }

    public AppPlanHealthCheck? HealthCheck { get; set; }

    public Dictionary<string, string> Labels { get; set; } = new(StringComparer.Ordinal);
}

public sealed class AppPlanPort
{
    public string Name { get; set; } = string.Empty;

    public int ContainerPort { get; set; }

    public int HostPort { get; set; }

    public string Protocol { get; set; } = "tcp";
}

public sealed class AppPlanMount
{
    /// <summary>命名卷名；由控制面按部署生成，跨修订稳定。</summary>
    public string Volume { get; set; } = string.Empty;

    public string ContainerPath { get; set; } = string.Empty;

    public bool ReadOnly { get; set; }
}

public sealed class AppPlanFile
{
    public string ContainerPath { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    /// <summary>八进制权限。</summary>
    public int Mode { get; set; } = 0x1A4;
}

public sealed class AppPlanResources
{
    public double? Cpus { get; set; }

    public long? MemoryBytes { get; set; }
}

public sealed class AppPlanHealthCheck
{
    public List<string> Command { get; set; } = [];

    public int IntervalSeconds { get; set; } = 10;

    public int TimeoutSeconds { get; set; } = 3;

    public int Retries { get; set; } = 3;

    public int StartPeriodSeconds { get; set; }
}

public sealed class AppPlanHooks
{
    public List<string> PostStart { get; set; } = [];

    public List<string> PreStop { get; set; } = [];
}

public sealed record AppPortAssignment(
    string ContainerName,
    string PortName,
    int ContainerPort,
    string Protocol,
    int HostPort);

/// <summary>把 manifest 编译成计划模板；参数保留占位，由 <see cref="AppPlanRenderer"/> 下发前替换。</summary>
public static class AppPlanBuilder
{
    public static AppPlan Build(
        AppPackageManifest manifest,
        Guid deploymentId,
        Guid revisionId,
        int revisionNumber,
        IReadOnlyList<AppPortAssignment> ports,
        string packageSlug,
        string deploymentName)
    {
        var shortId = deploymentId.ToString("N")[..12];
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
            var name = $"cardo-app-{shortId}-{container.Name}";
            var assigned = ports
                .Where(x => string.Equals(x.ContainerName, container.Name, StringComparison.Ordinal))
                .ToList();

            var planContainer = new AppPlanContainer
            {
                Name = name,
                Alias = container.Name,
                SharedAlias = $"{Sanitize(deploymentName)}-{container.Name}",
                Image = container.Image,
                Command = [.. container.Command],
                Args = [.. container.Args],
                Env = container.Env.ToDictionary(
                    x => x.Name,
                    x => x.Value ?? string.Empty,
                    StringComparer.Ordinal),
                Ports = assigned
                    .Select(x => new AppPlanPort
                    {
                        Name = x.PortName,
                        ContainerPort = x.ContainerPort,
                        HostPort = x.HostPort,
                        Protocol = x.Protocol,
                    })
                    .ToList(),
                Mounts = container.Volumes
                    .Select(x => new AppPlanMount
                    {
                        Volume = $"cardo-app-{shortId}-{x.Name}",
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
                    })
                    .ToList(),
                Resources = container.Resources is null
                    ? null
                    : new AppPlanResources
                    {
                        Cpus = container.Resources.Cpus,
                        MemoryBytes = container.Resources.MemoryBytes,
                    },
                HealthCheck = container.HealthCheck is null
                    ? null
                    : new AppPlanHealthCheck
                    {
                        Command = [.. container.HealthCheck.Command],
                        IntervalSeconds = container.HealthCheck.IntervalSeconds,
                        TimeoutSeconds = container.HealthCheck.TimeoutSeconds,
                        Retries = container.HealthCheck.Retries,
                        StartPeriodSeconds = container.HealthCheck.StartPeriodSeconds,
                    },
                Labels = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["cardo.app.deployment"] = deploymentId.ToString(),
                    ["cardo.app.revision"] = revisionId.ToString(),
                    ["cardo.app.revision_number"] = revisionNumber.ToString(),
                    ["cardo.app.package"] = packageSlug,
                    ["cardo.app.container"] = container.Name,
                },
            };

            plan.Containers.Add(planContainer);
        }

        foreach (var process in manifest.Spec.Processes)
        {
            var unit = $"cardo-app-{shortId}-{process.Name}";
            var assigned = ports
                .Where(x => string.Equals(x.ContainerName, process.Name, StringComparison.Ordinal))
                .ToList();

            plan.Processes.Add(new AppPlanProcess
            {
                Name = unit,
                Alias = process.Name,
                Unit = unit,
                ArtifactUrl = process.ArtifactUrl,
                Sha256 = process.Sha256,
                Command = process.Command,
                Args = [.. process.Args],
                WorkingDir = process.WorkingDir,
                User = process.User,
                Env = process.Env.ToDictionary(
                    x => x.Name,
                    x => x.Value ?? string.Empty,
                    StringComparer.Ordinal),
                Ports = assigned
                    .Select(x => new AppPlanPort
                    {
                        Name = x.PortName,
                        ContainerPort = x.ContainerPort,
                        HostPort = x.HostPort,
                        Protocol = x.Protocol,
                    })
                    .ToList(),
                Files = process.Files
                    .Select(x => new AppPlanProcessFile
                    {
                        Path = x.Path,
                        Content = x.Content,
                        Mode = x.Mode,
                    })
                    .ToList(),
                RestartPolicy = process.RestartPolicy,
                HealthCheck = process.HealthCheck is null
                    ? null
                    : new AppPlanHealthCheck
                    {
                        Command = [.. process.HealthCheck.Command],
                        IntervalSeconds = process.HealthCheck.IntervalSeconds,
                        TimeoutSeconds = process.HealthCheck.TimeoutSeconds,
                        Retries = process.HealthCheck.Retries,
                        StartPeriodSeconds = process.HealthCheck.StartPeriodSeconds,
                    },
                Labels = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["cardo.app.deployment"] = deploymentId.ToString(),
                    ["cardo.app.revision"] = revisionId.ToString(),
                    ["cardo.app.revision_number"] = revisionNumber.ToString(),
                    ["cardo.app.package"] = packageSlug,
                    ["cardo.app.process"] = process.Name,
                },
            });
        }

        return plan;
    }

    private static string Sanitize(string value)
    {
        var chars = value.Trim().ToLowerInvariant()
            .Select(x => char.IsLetterOrDigit(x) || x == '-' ? x : '-')
            .ToArray();
        return new string(chars).Trim('-');
    }
}

/// <summary>把非敏感配置与解密后的密钥替换进计划模板。</summary>
public static class AppPlanRenderer
{
    public static string Render(
        string planTemplateJson,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets,
        Func<string, string>? artifactUrlSigner = null)
    {
        var plan = System.Text.Json.JsonSerializer.Deserialize<AppPlan>(
                       planTemplateJson, AppPackageManifestParser.JsonOptions)
                   ?? throw new InvalidOperationException("部署计划模板为空。");

        foreach (var container in plan.Containers)
        {
            container.Command = container.Command.Select(x => Replace(x, config, secrets)).ToList();
            container.Args = container.Args.Select(x => Replace(x, config, secrets)).ToList();
            container.Env = container.Env.ToDictionary(
                x => x.Key,
                x => Replace(x.Value, config, secrets),
                StringComparer.Ordinal);
            container.Files = container.Files
                .Select(x => new AppPlanFile
                {
                    ContainerPath = x.ContainerPath,
                    Content = Replace(x.Content, config, secrets),
                    Mode = x.Mode,
                })
                .ToList();

            if (container.HealthCheck is { } health)
            {
                health.Command = health.Command.Select(x => Replace(x, config, secrets)).ToList();
            }
        }

        foreach (var process in plan.Processes)
        {
            process.Command = Replace(process.Command, config, secrets);
            process.Args = process.Args.Select(x => Replace(x, config, secrets)).ToList();
            process.Env = process.Env.ToDictionary(
                x => x.Key,
                x => Replace(x.Value, config, secrets),
                StringComparer.Ordinal);
            process.WorkingDir = ReplaceOptional(process.WorkingDir, config, secrets);
            process.User = ReplaceOptional(process.User, config, secrets);
            process.Files = process.Files
                .Select(x => new AppPlanProcessFile
                {
                    Path = x.Path,
                    Content = Replace(x.Content, config, secrets),
                    Mode = x.Mode,
                })
                .ToList();

            if (process.ArtifactUrl is { } artifactUrl)
            {
                var rendered = Replace(artifactUrl, config, secrets);
                process.ArtifactUrl = artifactUrlSigner?.Invoke(rendered) ?? rendered;
            }

            if (process.HealthCheck is { } health)
            {
                health.Command = health.Command.Select(x => Replace(x, config, secrets)).ToList();
            }
        }

        plan.Hooks.PostStart = plan.Hooks.PostStart.Select(x => Replace(x, config, secrets)).ToList();
        plan.Hooks.PreStop = plan.Hooks.PreStop.Select(x => Replace(x, config, secrets)).ToList();

        return System.Text.Json.JsonSerializer.Serialize(plan, AppPackageManifestParser.JsonOptions);
    }

    private static string? ReplaceOptional(
        string? value,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets)
        => value is null ? null : Replace(value, config, secrets);

    private static string Replace(
        string value,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets)
        => System.Text.RegularExpressions.Regex.Replace(
            value,
            @"\$\{param:([a-z][A-Za-z0-9_]{0,63})\}",
            match =>
            {
                var key = match.Groups[1].Value;
                if (secrets.TryGetValue(key, out var secret))
                {
                    return secret;
                }

                if (config.TryGetValue(key, out var plain))
                {
                    return plain;
                }

                throw new InvalidOperationException($"参数 {key} 没有取值。");
            });
}
