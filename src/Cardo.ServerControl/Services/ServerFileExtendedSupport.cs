using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>批量文件操作的参数规范化；路径统一走 <see cref="ServerPathPolicy"/>。</summary>
internal static class ServerFileExtendedSupport
{
    private const int MaxBatchPaths = 200;

    public static IReadOnlyList<string> NormalizePaths(IReadOnlyList<string>? paths)
    {
        if (paths is null || paths.Count == 0)
        {
            return [];
        }

        if (paths.Count > MaxBatchPaths)
        {
            throw BusinessErrorException.InvalidField(
                "file_path_invalid",
                "paths",
                $"单次最多操作 {MaxBatchPaths} 个路径。");
        }

        var result = new List<string>(paths.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in paths)
        {
            var normalized = ServerPathPolicy.RequireWritablePath(item);
            if (seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    public static string? NormalizeFormat(string? format)
    {
        var value = (format ?? string.Empty).Trim().ToLowerInvariant();

        if (value.Length == 0)
        {
            return null;
        }

        if (value is not ("tar.gz" or "tgz" or "zip"))
        {
            throw BusinessErrorException.InvalidField(
                "file_format_invalid",
                "format",
                "只支持 tar.gz 与 zip。");
        }

        return value;
    }
}
