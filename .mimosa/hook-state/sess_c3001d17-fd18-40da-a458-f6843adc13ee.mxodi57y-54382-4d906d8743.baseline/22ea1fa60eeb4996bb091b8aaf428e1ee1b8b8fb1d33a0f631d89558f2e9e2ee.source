using System.Text.RegularExpressions;

namespace Cardo.Apps.Infrastructure;

/// <summary>制品位置/多架构与 systemd 守护参数的校验。</summary>
public sealed partial class AppPackageValidator
{
    private static void ValidateArtifact(
        AppManifestProcess process,
        string prefix,
        Dictionary<string, string[]> errors)
    {
        var arches = new HashSet<string>(StringComparer.Ordinal);
        foreach (var artifact in process.Artifacts)
        {
            if (artifact.Arch is not ("amd64" or "arm64"))
            {
                Add(errors, $"{prefix}.artifacts", "多架构制品的 arch 只能是 amd64 或 arm64。");
            }
            else if (!arches.Add(artifact.Arch))
            {
                Add(errors, $"{prefix}.artifacts[{artifact.Arch}]", "同一架构只能声明一个制品。");
            }

            ValidateArtifactLocation(artifact.Url, $"{prefix}.artifacts[{artifact.Arch}].url", errors);

            if (!Sha256Regex().IsMatch(artifact.Sha256 ?? string.Empty))
            {
                Add(errors, $"{prefix}.artifacts[{artifact.Arch}].sha256", "制品必须提供 64 位小写十六进制 SHA-256。");
            }
        }

        if (process.Artifacts.Count > 0)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(process.ArtifactUrl))
        {
            if (process.Sha256 is not null)
            {
                Add(errors, $"{prefix}.artifactUrl", "提供 sha256 时必须同时提供 artifactUrl。");
            }

            return;
        }

        ValidateArtifactLocation(process.ArtifactUrl, $"{prefix}.artifactUrl", errors);

        if (process.Sha256 is null || !Sha256Regex().IsMatch(process.Sha256))
        {
            Add(errors, $"{prefix}.sha256", "制品必须提供 64 位小写十六进制 SHA-256。");
        }
    }

    private static void ValidateArtifactLocation(
        string? url,
        string field,
        Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > 2000)
        {
            Add(errors, field, "制品地址不能为空且不能超过 2000 字符。");
            return;
        }

        if (!url.StartsWith('/')
            && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            Add(errors, field, "制品地址必须是 / 开头的控制面路径或 http(s) URL。");
        }
    }

    private static void ValidateSystemdOptions(
        AppManifestProcess process,
        string prefix,
        Dictionary<string, string[]> errors)
    {
        if (process.KillSignal is { } signal && !SignalRegex().IsMatch(signal))
        {
            Add(errors, $"{prefix}.killSignal", "优雅停机信号必须形如 SIGTERM。");
        }

        if (process.TimeoutStopSeconds is < 1 or > 600
            || process.RestartDelaySeconds is < 0 or > 600)
        {
            Add(errors, $"{prefix}.timeoutStopSeconds", "停机超时与重启间隔必须在允许范围内。");
        }

        if (process.ExecReload is { Length: > 2000 })
        {
            Add(errors, $"{prefix}.execReload", "热重载命令不能超过 2000 字符。");
        }

        foreach (var unit in process.After.Concat(process.Requires))
        {
            if (unit.Length > 255 || unit.Any(char.IsControl) || unit.Contains(' '))
            {
                Add(errors, $"{prefix}.after", "依赖单元名不合法。");
                break;
            }
        }

        if (process.CpuQuota is { } quota && !CpuQuotaRegex().IsMatch(quota))
        {
            Add(errors, $"{prefix}.cpuQuota", "CPU 配额必须形如 150%。");
        }

        foreach (var memory in new[] { process.MemoryMax, process.MemoryHigh })
        {
            if (memory is not null && !MemoryRegex().IsMatch(memory))
            {
                Add(errors, $"{prefix}.memoryMax", "内存上限必须形如 512M 或 1G。");
            }
        }

        if (process.TasksMax is < 1 or > 1000000 || process.LimitNOFILE is < 64 or > 1048576)
        {
            Add(errors, $"{prefix}.tasksMax", "TasksMax 与 LimitNOFILE 超出允许范围。");
        }

        if (process.ProtectSystem is { } protect && protect is not ("strict" or "full" or "yes"))
        {
            Add(errors, $"{prefix}.protectSystem", "ProtectSystem 只能是 strict / full / yes。");
        }

        foreach (var path in process.ReadWritePaths)
        {
            if (!path.StartsWith('/') || path.Length > 1024)
            {
                Add(errors, $"{prefix}.readWritePaths", "可写路径必须是绝对路径。");
            }
        }

        foreach (var dataDir in process.DataDirs)
        {
            if (string.IsNullOrWhiteSpace(dataDir)
                || dataDir.Length > 128
                || ContainsTraversal(dataDir)
                || dataDir.StartsWith('/')
                || !dataDir.All(x => char.IsAsciiLetterOrDigit(x) || x is '-' or '_' or '.'))
            {
                Add(errors, $"{prefix}.dataDirs", "持久化目录必须是部署目录下的安全相对名。");
            }
        }

        if (process.LogMode is not ("journal" or "file"))
        {
            Add(errors, $"{prefix}.logMode", "日志模式只能是 journal 或 file。");
        }

        if (process.LogMaxSizeMB is < 1 or > 10240 || process.LogMaxFiles is < 1 or > 20)
        {
            Add(errors, $"{prefix}.logMaxSizeMB", "日志轮转参数超出允许范围。");
        }
    }
}
