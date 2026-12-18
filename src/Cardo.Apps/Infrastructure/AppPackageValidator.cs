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
    private static readonly string[] ArchValues = ["amd64", "arm64"];
    private static readonly string[] ProcessOsValues = ["linux", "windows"];
    private static readonly string[] RestartPolicies =
        ["always", "on-failure", "never", "unless-stopped", "no"];

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,80}$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugRegex();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex ContainerNameRegex();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex EnvNameRegex();

    [GeneratedRegex(@"^(?:[a-z0-9]+(?:[._-][a-z0-9]+)*(?::\d+)?/)?(?:[a-z0-9]+(?:[._-][a-z0-9]+)*/)*[a-z0-9]+(?:[._-][a-z0-9]+)*(?::[A-Za-z0-9_][A-Za-z0-9._-]*)?(?:@sha256:[a-f0-9]{64})?$", RegexOptions.CultureInvariant)]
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
        var isProcess = string.Equals(spec.Runtime, "process", StringComparison.Ordinal);
        if (!isProcess && !string.Equals(spec.Runtime, "container", StringComparison.Ordinal))
        {
            Add(errors, "spec.runtime", "runtime 只能是 container 或 process。");
        }

        if (isProcess)
        {
            ValidateProcesses(manifest, limits, errors);
        }
        else
        {
            ValidateContainers(spec, limits, errors);
        }

        ValidateParametersAndDependencies(manifest, errors);
        ValidateGatewayMetadata(manifest, errors);

        var allowedOs = isProcess ? ProcessOsValues : ["linux"];
        if (!allowedOs.Contains(spec.Constraints.Os, StringComparer.OrdinalIgnoreCase))
        {
            Add(
                errors,
                "spec.constraints.os",
                isProcess ? "process 运行时只支持 linux 或 windows 节点。" : "container 运行时只支持 linux 节点。");
        }

        foreach (var arch in spec.Constraints.Arch)
        {
            if (!ArchValues.Contains(arch, StringComparer.Ordinal))
            {
                Add(errors, "spec.constraints.arch", $"不支持的架构：{arch}。");
            }
        }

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

    private static AppPackageManifest Normalize(AppPackageManifest manifest)
    {
        manifest.Spec.Runtime = manifest.Spec.Runtime.Trim().ToLowerInvariant();

        if (manifest.Metadata.Gateway is { } gateway)
        {
            gateway.MetricsPort = string.IsNullOrWhiteSpace(gateway.MetricsPort)
                ? null
                : gateway.MetricsPort.Trim();
            gateway.Runtime ??= new AppManifestGatewayRuntime();
            gateway.Agent ??= new AppManifestGatewayAgent();
            gateway.Runtime.Kind = (gateway.Runtime.Kind ?? string.Empty).Trim().ToLowerInvariant();
            gateway.Runtime.ResourceName = (gateway.Runtime.ResourceName ?? string.Empty).Trim().ToLowerInvariant();
            gateway.Agent.Mode = (gateway.Agent.Mode ?? string.Empty).Trim().ToLowerInvariant();
        }

        foreach (var container in manifest.Spec.Containers)
        {
            container.Image = container.Image.Trim();
            if (container.RestartPolicy is not null)
            {
                container.RestartPolicy = container.RestartPolicy.Trim().ToLowerInvariant();
            }

            if (container.Registry is { } registry)
            {
                registry.Server = string.IsNullOrWhiteSpace(registry.Server) ? null : registry.Server.Trim();
                registry.Username = string.IsNullOrWhiteSpace(registry.Username) ? null : registry.Username.Trim();
                registry.PasswordParameter = string.IsNullOrWhiteSpace(registry.PasswordParameter)
                    ? null
                    : registry.PasswordParameter.Trim();
            }

            foreach (var env in container.Env)
            {
                env.Name = env.Name.Trim();
                env.Value = env.Value ?? (env.FromParameter is { } key ? $"${{param:{key}}}" : null);
                env.FromParameter = null;
            }

            foreach (var port in container.Ports)
            {
                port.Name = port.Name.Trim();
                port.Protocol = NormalizeProtocol(port.Protocol)!;
                port.DefaultHostIp = string.IsNullOrWhiteSpace(port.DefaultHostIp)
                    ? null
                    : port.DefaultHostIp.Trim();
            }

            foreach (var volume in container.Volumes)
            {
                volume.Name = volume.Name.Trim();
                volume.ContainerPath = volume.ContainerPath.Trim();
            }

            container.Networks = container.Networks
                .Select(x => x?.Trim() ?? string.Empty)
                .Where(x => x.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        foreach (var process in manifest.Spec.Processes)
        {
            process.Name = process.Name.Trim();
            process.RestartPolicy = process.RestartPolicy.Trim().ToLowerInvariant();
            process.ArtifactUrl = string.IsNullOrWhiteSpace(process.ArtifactUrl) ? null : process.ArtifactUrl.Trim();
            process.Sha256 = string.IsNullOrWhiteSpace(process.Sha256)
                ? null
                : process.Sha256.Trim().ToLowerInvariant();
            process.Command = process.Command.Trim();
            process.WorkingDir = string.IsNullOrWhiteSpace(process.WorkingDir) ? null : process.WorkingDir.Trim();

            foreach (var env in process.Env)
            {
                env.Name = env.Name.Trim();
                env.Value = env.Value ?? (env.FromParameter is { } key ? $"${{param:{key}}}" : null);
                env.FromParameter = null;
            }

            foreach (var port in process.Ports)
            {
                port.Name = port.Name.Trim();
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

    private static string? NormalizeProtocol(string? protocol)
        => (protocol ?? string.Empty).Trim().ToLowerInvariant() switch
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
