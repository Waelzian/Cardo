using System.Text.RegularExpressions;

namespace Cardo.Apps.Infrastructure;

/// <summary>容器运行时的 manifest 校验；与进程规则共享参数、约束与占位符检查。</summary>
public sealed partial class AppPackageValidator
{
    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex NetworkNameRegex();

    [GeneratedRegex("^cardo-app-[0-9a-f]{12}$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DeploymentNetworkRegex();

    [GeneratedRegex(
        @"^(?=.{1,253}$)[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex ExtraHostNameRegex();

    private void ValidateContainers(
        AppManifestSpec spec,
        AppStoreOptions limits,
        Dictionary<string, string[]> errors)
    {
        if (spec.Containers.Count is < 1 || spec.Containers.Count > limits.MaxContainersPerPackage)
        {
            Add(errors, "spec.containers", $"容器数量必须在 1-{limits.MaxContainersPerPackage} 之间。");
        }

        var containerNames = new HashSet<string>(StringComparer.Ordinal);
        var fileTotal = 0L;
        foreach (var container in spec.Containers)
        {
            var prefix = $"spec.containers[{container.Name}]";
            if (!ContainerNameRegex().IsMatch(container.Name))
            {
                Add(errors, $"{prefix}.name", "容器名只能是小写字母、数字与连字符，最长 63。");
            }
            else if (!containerNames.Add(container.Name))
            {
                Add(errors, $"{prefix}.name", "容器名重复。");
            }

            ValidateImage(container.Image, $"{prefix}.image", errors);

            foreach (var env in container.Env)
            {
                if (!EnvNameRegex().IsMatch(env.Name))
                {
                    Add(errors, $"{prefix}.env", $"环境变量名不合法：{env.Name}。");
                }

                if (string.IsNullOrEmpty(env.Value) == string.IsNullOrEmpty(env.FromParameter))
                {
                    Add(errors, $"{prefix}.env[{env.Name}]", "value 与 fromParameter 必须二选一。");
                }
            }

            var portNames = new HashSet<string>(StringComparer.Ordinal);
            var portKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var port in container.Ports)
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
                    Add(errors, $"{prefix}.ports[{port.Name}]", "容器端口必须在 1-65535。");
                }

                if (port.DefaultHostPort is < 1 or > 65535)
                {
                    Add(errors, $"{prefix}.ports[{port.Name}]", "默认 host 端口必须在 1-65535。");
                }

                if (!portKeys.Add($"{protocol}/{port.ContainerPort}"))
                {
                    Add(errors, $"{prefix}.ports[{port.Name}]", "同一容器内协议+端口重复。");
                }
            }

            var volumeNames = new HashSet<string>(StringComparer.Ordinal);
            var volumePaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var volume in container.Volumes)
            {
                if (string.IsNullOrWhiteSpace(volume.Name) || !volumeNames.Add(volume.Name))
                {
                    Add(errors, $"{prefix}.volumes", "卷名不能为空且不能重复。");
                }

                if (!IsAbsoluteContainerPath(volume.ContainerPath))
                {
                    Add(errors, $"{prefix}.volumes[{volume.Name}]", "卷挂载路径必须是容器内绝对路径。");
                }
                else if (!volumePaths.Add(volume.ContainerPath))
                {
                    Add(errors, $"{prefix}.volumes[{volume.Name}]", "卷挂载路径重复。");
                }
            }

            if (container.Files.Count > limits.MaxFilesPerContainer)
            {
                Add(errors, $"{prefix}.files", $"单容器文件不能超过 {limits.MaxFilesPerContainer} 个。");
            }

            var filePaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in container.Files)
            {
                if (!IsAbsoluteContainerPath(file.Path))
                {
                    Add(errors, $"{prefix}.files", $"文件路径必须是容器内绝对路径：{file.Path}。");
                }
                else if (!filePaths.Add(file.Path))
                {
                    Add(errors, $"{prefix}.files", $"文件路径重复：{file.Path}。");
                }

                var size = System.Text.Encoding.UTF8.GetByteCount(file.Content);
                if (size > limits.MaxFileBytes)
                {
                    Add(errors, $"{prefix}.files[{file.Path}]", $"单文件不能超过 {limits.MaxFileBytes} 字节。");
                }

                fileTotal += size;

                if (file.Mode is < 0 or > 0x1FF)
                {
                    Add(errors, $"{prefix}.files[{file.Path}]", "文件权限必须在 0-0777。");
                }
            }

            if (container.Resources is { } resources)
            {
                if (resources.Cpus is < 0.1 or > 64)
                {
                    Add(errors, $"{prefix}.resources.cpus", "CPU 必须在 0.1-64 核之间。");
                }

                if (resources.MemoryBytes is < 16 * 1024 * 1024 or > 64L * 1024 * 1024 * 1024)
                {
                    Add(errors, $"{prefix}.resources.memoryBytes", "内存必须在 16MiB-64GiB 之间。");
                }
            }

            if (container.ShmSizeBytes is < 0 or > 8L * 1024 * 1024 * 1024)
            {
                Add(errors, $"{prefix}.shmSizeBytes", "/dev/shm 必须在 0-8GiB 之间。");
            }

            if (container.RestartPolicy is not null
                && !RestartPolicies.Contains(container.RestartPolicy, StringComparer.Ordinal))
            {
                Add(errors, $"{prefix}.restartPolicy", "重启策略只能是 always / on-failure / never / unless-stopped。");
            }

            if (container.NetworkMode is { } networkMode
                && networkMode != "bridge" && networkMode != "host" && networkMode != "none"
                && !ContainerNameRegex().IsMatch(networkMode))
            {
                Add(errors, $"{prefix}.networkMode", "网络模式只能是 bridge / host / none 或合法网络名。");
            }

            foreach (var network in container.Networks)
            {
                var name = network?.Trim() ?? string.Empty;
                if (!NetworkNameRegex().IsMatch(name))
                {
                    Add(errors, $"{prefix}.networks", $"网络名不合法：{network}。");
                    continue;
                }

                if (name.Equals("cardo-apps", StringComparison.OrdinalIgnoreCase)
                    || DeploymentNetworkRegex().IsMatch(name))
                {
                    Add(errors, $"{prefix}.networks[{name}]", "不能连接 cardo-apps 或部署专属网络。");
                }
            }

            foreach (var extraHost in container.ExtraHosts)
            {
                var separator = extraHost?.IndexOf(':') ?? -1;
                if (separator <= 0 || separator == extraHost!.Length - 1)
                {
                    Add(errors, $"{prefix}.extraHosts", $"额外主机必须是 host:address 格式：{extraHost}。");
                    continue;
                }

                var host = extraHost[..separator];
                var address = extraHost[(separator + 1)..];
                if (!ExtraHostNameRegex().IsMatch(host))
                {
                    Add(errors, $"{prefix}.extraHosts[{host}]", "额外主机名不合法。");
                }

                if (string.IsNullOrWhiteSpace(address)
                    || address.Any(char.IsControl)
                    || address.Any(char.IsWhiteSpace))
                {
                    Add(errors, $"{prefix}.extraHosts[{host}]", "额外主机地址不能为空，且不能包含空白或换行。");
                }
            }

            foreach (var bind in container.Binds)
            {
                if (string.IsNullOrWhiteSpace(bind.Source)
                    || bind.Source.Length > 1024
                    || !bind.Source.StartsWith('/')
                    || bind.Source.Replace('\\', '/').Split('/').Any(x => x == ".."))
                {
                    Add(errors, $"{prefix}.binds", "宿主挂载必须是绝对路径且不能包含 ..。");
                }

                if (!IsAbsoluteContainerPath(bind.ContainerPath))
                {
                    Add(errors, $"{prefix}.binds[{bind.ContainerPath}]", "挂载目标必须是容器内绝对路径。");
                }
            }

            var ulimitNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ulimit in container.Ulimits)
            {
                if (string.IsNullOrWhiteSpace(ulimit.Name) || !ulimitNames.Add(ulimit.Name))
                {
                    Add(errors, $"{prefix}.ulimits", "ulimit 名称不能为空且不能重复。");
                }

                if (ulimit.Soft < 0 || ulimit.Hard < ulimit.Soft)
                {
                    Add(errors, $"{prefix}.ulimits[{ulimit.Name}]", "ulimit 必须满足 0 ≤ soft ≤ hard。");
                }
            }

            ValidateHealth(container.HealthCheck, prefix, "command", errors);
        }

        if (fileTotal > limits.MaxTotalFileBytes)
        {
            Add(errors, "spec.containers.files", $"全部文件总量不能超过 {limits.MaxTotalFileBytes} 字节。");
        }
    }

    private static void ValidateHealth(
        AppManifestHealthCheck? health,
        string prefix,
        string runtime,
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
                    Add(errors, $"{prefix}.healthCheck.command", "command 类型的健康检查必须提供命令。");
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
}
