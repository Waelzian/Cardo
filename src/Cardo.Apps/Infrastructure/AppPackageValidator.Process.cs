using System.Text.RegularExpressions;

namespace Cardo.Apps.Infrastructure;

/// <summary>原生程序运行时的 manifest 校验；与容器规则共享参数、约束与占位符检查。</summary>
public sealed partial class AppPackageValidator
{
    [GeneratedRegex("^[a-f0-9]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Regex();

    [GeneratedRegex("^SIG[A-Z0-9]{1,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex SignalRegex();

    [GeneratedRegex(@"^\d{1,3}%$", RegexOptions.CultureInvariant)]
    private static partial Regex CpuQuotaRegex();

    [GeneratedRegex(@"^\d{1,6}[KMGT]?$", RegexOptions.CultureInvariant)]
    private static partial Regex MemoryRegex();

    private void ValidateProcesses(
        AppPackageManifest manifest,
        AppStoreOptions limits,
        Dictionary<string, string[]> errors)
    {
        var spec = manifest.Spec;
        if (spec.Containers.Count > 0)
        {
            Add(errors, "spec.containers", "process 运行时不能同时声明 containers。");
        }

        if (spec.Processes.Count is < 1 || spec.Processes.Count > limits.MaxContainersPerPackage)
        {
            Add(errors, "spec.processes", $"进程数量必须在 1-{limits.MaxContainersPerPackage} 之间。");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var fileTotal = 0L;
        foreach (var process in spec.Processes)
        {
            var prefix = $"spec.processes[{process.Name}]";
            if (!ContainerNameRegex().IsMatch(process.Name))
            {
                Add(errors, $"{prefix}.name", "进程名只能是小写字母、数字与连字符，最长 63。");
            }
            else if (!names.Add(process.Name))
            {
                Add(errors, $"{prefix}.name", "进程名重复。");
            }

            ValidateArtifact(process, prefix, errors);

            if (process.Command.Length > 2000)
            {
                Add(errors, $"{prefix}.command", "启动命令不能超过 2000 字符。");
            }
            else if (string.IsNullOrWhiteSpace(process.Command)
                     && string.IsNullOrWhiteSpace(process.ArtifactUrl)
                     && process.Artifacts.Count == 0)
            {
                Add(errors, $"{prefix}.command", "必须填写启动命令，或提供可下载的制品。");
            }

            if (process.Args.Count > 64 || process.Args.Any(x => x.Length > 4096))
            {
                Add(errors, $"{prefix}.args", "启动参数不能超过 64 项，单项不超过 4096 字符。");
            }

            if (process.WorkingDir is { Length: > 500 } || ContainsTraversal(process.WorkingDir))
            {
                Add(errors, $"{prefix}.workingDir", "工作目录不能超过 500 字符，且不能包含 ..。");
            }

            if (process.User is { Length: > 100 } || process.User?.Any(char.IsControl) == true)
            {
                Add(errors, $"{prefix}.user", "运行用户不合法。");
            }

            if (!new[] { "always", "on-failure", "never" }
                    .Contains(process.RestartPolicy.Trim().ToLowerInvariant(), StringComparer.Ordinal))
            {
                Add(errors, $"{prefix}.restartPolicy", "重启策略只能是 always / on-failure / never。");
            }

            ValidateSystemdOptions(process, prefix, errors);
            ValidateProcessEnv(process.Env, prefix, errors);
            ValidateProcessPorts(process.Ports, prefix, errors);
            fileTotal += ValidateProcessFiles(process, prefix, limits, errors);
            ValidateProcessHealth(process.HealthCheck, prefix, errors);
        }

        if (fileTotal > limits.MaxTotalFileBytes)
        {
            Add(errors, "spec.processes.files", $"全部文件总量不能超过 {limits.MaxTotalFileBytes} 字节。");
        }
    }

    private static void ValidateProcessEnv(
        List<AppManifestEnv> envs,
        string prefix,
        Dictionary<string, string[]> errors)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var env in envs)
        {
            if (!EnvNameRegex().IsMatch(env.Name))
            {
                Add(errors, $"{prefix}.env", $"环境变量名不合法：{env.Name}。");
            }
            else if (!names.Add(env.Name))
            {
                Add(errors, $"{prefix}.env[{env.Name}]", "环境变量名重复。");
            }

            if (string.IsNullOrEmpty(env.Value) == string.IsNullOrEmpty(env.FromParameter))
            {
                Add(errors, $"{prefix}.env[{env.Name}]", "value 与 fromParameter 必须二选一。");
            }
        }
    }

    private static void ValidateProcessPorts(
        List<AppManifestPort> ports,
        string prefix,
        Dictionary<string, string[]> errors)
    {
        var portNames = new HashSet<string>(StringComparer.Ordinal);
        var portKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var port in ports)
        {
            if (string.IsNullOrWhiteSpace(port.Name) || !portNames.Add(port.Name))
            {
                Add(errors, $"{prefix}.ports", "端口名不能为空且不能重复。");
            }

            var protocol = NormalizeProtocol(port.Protocol);
            if (protocol is null)
            {
                Add(errors, $"{prefix}.ports[{port.Name}]", "协议只能是 tcp 或 udp。");
            }

            if (port.ContainerPort is < 1 or > 65535)
            {
                Add(errors, $"{prefix}.ports[{port.Name}]", "监听端口必须在 1-65535。");
            }

            if (port.DefaultHostPort is < 1 or > 65535)
            {
                Add(errors, $"{prefix}.ports[{port.Name}]", "默认 host 端口必须在 1-65535。");
            }

            if (protocol is not null && !portKeys.Add($"{protocol}/{port.ContainerPort}"))
            {
                Add(errors, $"{prefix}.ports[{port.Name}]", "同一进程内协议+端口重复。");
            }
        }
    }

    private static long ValidateProcessFiles(
        AppManifestProcess process,
        string prefix,
        AppStoreOptions limits,
        Dictionary<string, string[]> errors)
    {
        if (process.Files.Count > limits.MaxFilesPerContainer)
        {
            Add(errors, $"{prefix}.files", $"单进程文件不能超过 {limits.MaxFilesPerContainer} 个。");
        }

        var paths = new HashSet<string>(StringComparer.Ordinal);
        var total = 0L;
        foreach (var file in process.Files)
        {
            if (string.IsNullOrWhiteSpace(file.Path)
                || file.Path.Length > 500
                || ContainsTraversal(file.Path)
                || file.Path.StartsWith('/')
                || file.Path.Contains(':'))
            {
                Add(errors, $"{prefix}.files", $"文件路径必须是工作目录下的相对路径：{file.Path}。");
            }
            else if (!paths.Add(file.Path))
            {
                Add(errors, $"{prefix}.files", $"文件路径重复：{file.Path}。");
            }

            var size = System.Text.Encoding.UTF8.GetByteCount(file.Content);
            if (size > limits.MaxFileBytes)
            {
                Add(errors, $"{prefix}.files[{file.Path}]", $"单文件不能超过 {limits.MaxFileBytes} 字节。");
            }

            total += size;

            if (file.Mode is < 0 or > 0x1FF)
            {
                Add(errors, $"{prefix}.files[{file.Path}]", "文件权限必须在 0-0777。");
            }
        }

        return total;
    }

    private static void ValidateProcessHealth(
        AppManifestHealthCheck? health,
        string prefix,
        Dictionary<string, string[]> errors)
    {
        if (health is null)
        {
            return;
        }

        var type = string.IsNullOrWhiteSpace(health.Type) ? "command" : health.Type;
        switch (type)
        {
            case "command":
                if (health.Command.Count == 0)
                {
                    Add(errors, $"{prefix}.healthCheck.command", "健康检查命令不能为空。");
                }

                break;

            case "http":
                if (string.IsNullOrWhiteSpace(health.Url)
                    || (!health.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                        && !health.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    Add(errors, $"{prefix}.healthCheck.url", "http 探针必须提供 http(s) 地址。");
                }

                break;

            case "tcp":
                if (health.Port is null or < 1 or > 65535)
                {
                    Add(errors, $"{prefix}.healthCheck.port", "tcp 探针端口必须在 1-65535。");
                }

                break;

            default:
                Add(errors, $"{prefix}.healthCheck.type", "健康检查类型只能是 command / http / tcp。");
                break;
        }

        if (health.IntervalSeconds is < 1 or > 3600
            || health.TimeoutSeconds is < 1 or > 300
            || health.Retries is < 1 or > 20
            || health.StartPeriodSeconds is < 0 or > 3600)
        {
            Add(errors, $"{prefix}.healthCheck", "健康检查时间与重试次数超出允许范围。");
        }
    }

    private static bool ContainsTraversal(string? value)
        => value is not null
           && value.Replace('\\', '/').Split('/').Any(segment => segment == "..");
}
