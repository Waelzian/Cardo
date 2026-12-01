using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Infrastructure;

/// <summary>
/// 服务器文件路径策略。面板可能运行在与目标服务器不同的操作系统上，
/// 因此只做跨平台的字符串规范化，最终逃逸判定由代理用 <c>filepath.EvalSymlinks</c> 兜底。
/// </summary>
public static class ServerPathPolicy
{
    public static string Normalize(string? path)
    {
        var value = (path ?? string.Empty).Trim();
        if (value.Length == 0 || value == "/" || value == ".")
        {
            return "/";
        }

        var unified = value.Replace('\\', '/');
        var segments = unified.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(segment => segment is "." or ".."))
        {
            throw BusinessErrorException.Invalid(
                "file_path_invalid",
                "路径不允许包含相对目录片段。");
        }

        var prefix = unified.StartsWith('/') ? "/" : string.Empty;
        return prefix + string.Join('/', segments);
    }

    /// <summary>写操作路径必须非空，且不能是文件系统根或白名单根目录本身。</summary>
    public static string RequireWritablePath(string? path, IReadOnlyList<string> roots)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw BusinessErrorException.InvalidField(
                "file_path_invalid",
                "path",
                "路径不能为空。");
        }

        var normalized = Normalize(path);

        if (normalized == "/")
        {
            throw BusinessErrorException.Invalid("file_path_invalid", "不允许对根目录执行写操作。");
        }

        foreach (var root in roots)
        {
            if (Normalize(root) == normalized)
            {
                throw BusinessErrorException.Invalid(
                    "file_path_invalid",
                    "不允许对白名单根目录本身执行写操作。");
            }
        }

        EnsureWritable(normalized, roots);
        return normalized;
    }

    /// <summary>根目录为空时只允许读取；写操作必须配置白名单根目录。</summary>
    public static void EnsureWritable(string path, IReadOnlyList<string> roots)
    {
        if (roots.Count == 0)
        {
            throw BusinessErrorException.Invalid(
                "file_roots_not_configured",
                "服务器未配置允许的根目录，禁止文件写操作。");
        }

        EnsureWithinRoots(path, roots);
    }

    /// <summary>配置了根目录时读取同样受限；未配置时允许只读浏览。</summary>
    public static void EnsureReadable(string path, IReadOnlyList<string> roots)
    {
        if (roots.Count > 0)
        {
            EnsureWithinRoots(path, roots);
        }
    }

    public static void EnsureWithinRoots(string path, IReadOnlyList<string> roots)
    {
        var normalized = Normalize(path);

        foreach (var root in roots)
        {
            var normalizedRoot = Normalize(root);
            if (normalizedRoot == "/")
            {
                return;
            }

            var rootWithSlash = normalizedRoot.TrimEnd('/') + "/";
            if (normalized == normalizedRoot
                || normalized.StartsWith(rootWithSlash, StringComparison.Ordinal))
            {
                return;
            }
        }

        throw BusinessErrorException.Invalid(
            "file_path_outside_roots",
            "路径不在服务器允许的根目录内。");
    }
}
