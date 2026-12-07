using System.Text.RegularExpressions;

namespace Cardo.Apps.Infrastructure;

/// <summary>容器运行时的 manifest 校验；与进程规则共享参数、约束与占位符检查。</summary>
public sealed partial class AppPackageValidator
{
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

            if (container.HealthCheck is { } health)
            {
                if (health.Command.Count == 0)
                {
                    Add(errors, $"{prefix}.healthCheck.command", "健康检查命令不能为空。");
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

        if (fileTotal > limits.MaxTotalFileBytes)
        {
            Add(errors, "spec.containers.files", $"全部文件总量不能超过 {limits.MaxTotalFileBytes} 字节。");
        }
    }
}
