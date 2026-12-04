using System.Text.RegularExpressions;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Cardo.Apps.Infrastructure;

/// <summary>
/// manifest 校验与镜像策略。校验失败一次性返回全部字段错误，便于上传界面定位。
/// </summary>
public sealed partial class AppPackageValidator(IOptions<AppStoreOptions> options)
{
    private static readonly string[] ParameterTypes = ["string", "int", "bool", "secret"];
    private static readonly string[] ArchValues = ["amd64", "arm64"];

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,80}$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugRegex();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex ContainerNameRegex();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex EnvNameRegex();

    [GeneratedRegex("^[a-z][A-Za-z0-9_]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ParameterKeyRegex();

    [GeneratedRegex(@"\$\{param:([a-z][A-Za-z0-9_]{0,63})\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._/-]*(?::[A-Za-z0-9._-]+)?(?:@sha256:[a-f0-9]{64})?$", RegexOptions.CultureInvariant)]
    private static partial Regex ImageRegex();

    public AppPackageManifest Validate(AppPackageManifest manifest)
    {
        var errors = new Dictionary<string, string[]>();
        var limits = options.Value;

        if (!string.Equals(manifest.ApiVersion, "cardo.dev/v1", StringComparison.Ordinal)
            || !string.Equals(manifest.Kind, "Application", StringComparison.Ordinal))
        {
            Add(errors, "apiVersion", "只支持 apiVersion=cardo.dev/v1、kind=Application。");
        }

        var metadata = manifest.Metadata;
        if (!SlugRegex().IsMatch(metadata.Slug))
        {
            Add(errors, "metadata.slug", "slug 只能是小写字母、数字与连字符，长度 2-81。");
        }

        if (string.IsNullOrWhiteSpace(metadata.Name) || metadata.Name.Length > 200)
        {
            Add(errors, "metadata.name", "名称不能为空且不能超过 200 字符。");
        }

        if (!SemanticVersion.TryParse(metadata.Version, out _))
        {
            Add(errors, "metadata.version", "版本必须是 SemVer，例如 1.2.3。");
        }

        if (metadata.Description is { Length: > 2000 })
        {
            Add(errors, "metadata.description", "描述不能超过 2000 字符。");
        }

        if (metadata.IconUrl is { Length: > 1000 })
        {
            Add(errors, "metadata.iconUrl", "图标地址不能超过 1000 字符。");
        }

        var spec = manifest.Spec;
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

        var parameterKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parameter in spec.Parameters)
        {
            var prefix = $"spec.parameters[{parameter.Key}]";
            if (!ParameterKeyRegex().IsMatch(parameter.Key) || !parameterKeys.Add(parameter.Key))
            {
                Add(errors, $"{prefix}.key", "参数 key 必须是小写字母开头的标识符且不能重复。");
            }

            if (string.IsNullOrWhiteSpace(parameter.Label) || parameter.Label.Length > 200)
            {
                Add(errors, $"{prefix}.label", "参数标签不能为空且不能超过 200 字符。");
            }

            if (!ParameterTypes.Contains(parameter.Type, StringComparer.Ordinal))
            {
                Add(errors, $"{prefix}.type", "参数类型只能是 string / int / bool / secret。");
            }

            if (parameter.Type == "secret" && parameter.Default is not null)
            {
                Add(errors, $"{prefix}.default", "secret 参数不能有默认值。");
            }

            if (parameter.Default is { } value)
            {
                if (parameter.Type == "int" && !int.TryParse(value, out _))
                {
                    Add(errors, $"{prefix}.default", "int 参数默认值必须是整数。");
                }

                if (parameter.Type == "bool" && !bool.TryParse(value, out _))
                {
                    Add(errors, $"{prefix}.default", "bool 参数默认值必须是 true/false。");
                }
            }

            if (parameter.Pattern is { Length: > 200 })
            {
                Add(errors, $"{prefix}.pattern", "正则不能超过 200 字符。");
            }
        }

        foreach (var dependency in spec.DependsOn)
        {
            if (!SlugRegex().IsMatch(dependency))
            {
                Add(errors, "spec.dependsOn", $"依赖包 slug 不合法：{dependency}。");
            }
            else if (string.Equals(dependency, metadata.Slug, StringComparison.Ordinal))
            {
                Add(errors, "spec.dependsOn", "不能依赖自身。");
            }
        }

        if (!string.Equals(spec.Constraints.Os, "linux", StringComparison.OrdinalIgnoreCase))
        {
            Add(errors, "spec.constraints.os", "v1 只支持 linux 节点。");
        }

        foreach (var arch in spec.Constraints.Arch)
        {
            if (!ArchValues.Contains(arch, StringComparer.Ordinal))
            {
                Add(errors, "spec.constraints.arch", $"不支持的架构：{arch}。");
            }
        }

        ValidateHooks(spec.Hooks.PostStart, "spec.hooks.postStart", errors);
        ValidateHooks(spec.Hooks.PreStop, "spec.hooks.preStop", errors);

        ValidatePlaceholders(manifest, parameterKeys, errors);

        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                "invalid_manifest",
                "应用包 manifest 校验失败。",
                errors);
        }

        return Normalize(manifest);
    }

    private void ValidateImage(string image, string field, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(image) || !ImageRegex().IsMatch(image))
        {
            Add(errors, field, "镜像引用不合法；必须包含 tag 或 digest，且只使用小写字符。");
            return;
        }

        var hasDigest = image.Contains("@sha256:", StringComparison.Ordinal);
        var withoutDigest = image.Split('@')[0];
        var lastColon = withoutDigest.LastIndexOf(':');
        var lastSlash = withoutDigest.LastIndexOf('/');
        var hasTag = lastColon > lastSlash;
        if (!hasDigest && !hasTag)
        {
            Add(errors, field, "镜像必须固定 tag 或 digest，不能使用 latest 隐式标签。");
            return;
        }

        var repository = NormalizeRepository(image);
        var allowed = options.Value.NormalizedRegistries();
        var permitted = allowed.Any(prefix =>
            repository.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || repository.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));

        if (!permitted)
        {
            Add(errors, field, $"镜像仓库不在允许列表：{repository}。");
        }
    }

    /// <summary>把镜像引用规范化为 registry/repository（无 tag/digest）。</summary>
    public static string NormalizeRepository(string image)
    {
        var withoutDigest = image.Split('@')[0];
        var lastColon = withoutDigest.LastIndexOf(':');
        var lastSlash = withoutDigest.LastIndexOf('/');
        if (lastColon > lastSlash)
        {
            withoutDigest = withoutDigest[..lastColon];
        }

        var firstSlash = withoutDigest.IndexOf('/');
        var firstSegment = firstSlash < 0 ? string.Empty : withoutDigest[..firstSlash];
        var hasRegistry = firstSegment.Contains('.')
                          || firstSegment.Contains(':')
                          || string.Equals(firstSegment, "localhost", StringComparison.Ordinal);

        if (hasRegistry)
        {
            return withoutDigest.ToLowerInvariant();
        }

        return firstSlash < 0
            ? $"docker.io/library/{withoutDigest}".ToLowerInvariant()
            : $"docker.io/{withoutDigest}".ToLowerInvariant();
    }

    private static void ValidateHooks(
        List<string> command,
        string field,
        Dictionary<string, string[]> errors)
    {
        if (command.Count == 0)
        {
            return;
        }

        if (command.Count > 32 || command.Any(x => x.Length > 4096))
        {
            Add(errors, field, "钩子命令过长。");
        }
    }

    private static void ValidatePlaceholders(
        AppPackageManifest manifest,
        HashSet<string> parameterKeys,
        Dictionary<string, string[]> errors)
    {
        foreach (var text in EnumerateStrings(manifest))
        {
            foreach (Match match in PlaceholderRegex().Matches(text))
            {
                if (!parameterKeys.Contains(match.Groups[1].Value))
                {
                    Add(errors, "spec.parameters", $"引用了未定义的参数：{match.Groups[1].Value}。");
                }
            }
        }
    }

    private static IEnumerable<string> EnumerateStrings(AppPackageManifest manifest)
    {
        foreach (var container in manifest.Spec.Containers)
        {
            foreach (var value in container.Command.Concat(container.Args))
            {
                yield return value;
            }

            foreach (var env in container.Env)
            {
                if (env.Value is not null)
                {
                    yield return env.Value;
                }
            }

            foreach (var file in container.Files)
            {
                yield return file.Content;
            }

            if (container.HealthCheck is { } health)
            {
                foreach (var value in health.Command)
                {
                    yield return value;
                }
            }
        }

        foreach (var value in manifest.Spec.Hooks.PostStart.Concat(manifest.Spec.Hooks.PreStop))
        {
            yield return value;
        }
    }

    private static AppPackageManifest Normalize(AppPackageManifest manifest)
    {
        foreach (var container in manifest.Spec.Containers)
        {
            foreach (var env in container.Env)
            {
                env.Value = env.Value ?? (env.FromParameter is { } key ? $"${{param:{key}}}" : null);
                env.FromParameter = null;
            }

            foreach (var port in container.Ports)
            {
                port.Protocol = NormalizeProtocol(port.Protocol)!;
            }
        }

        manifest.Spec.Constraints.Arch = manifest.Spec.Constraints.Arch
            .Distinct(StringComparer.Ordinal)
            .ToList();
        manifest.Spec.DependsOn = manifest.Spec.DependsOn
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return manifest;
    }

    private static string? NormalizeProtocol(string protocol)
        => protocol.Trim().ToLowerInvariant() switch
        {
            "tcp" => "tcp",
            "udp" => "udp",
            _ => null,
        };

    private static bool IsAbsoluteContainerPath(string path)
        => !string.IsNullOrWhiteSpace(path)
           && path.StartsWith('/')
           && !path.Contains("..", StringComparison.Ordinal)
           && path.Length <= 500;

    private static void Add(Dictionary<string, string[]> errors, string field, string message)
        => errors[field] = errors.TryGetValue(field, out var existing)
            ? [.. existing, message]
            : [message];
}
