using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Infrastructure;

/// <summary>
/// 服务器文件路径策略。面板只做跨平台规范化与长度/形态校验；
/// 是否允许访问由服务器能力开关决定，最终的符号链接逃逸判定由代理用
/// <c>filepath.EvalSymlinks</c> 兜底。Windows 尾随空格/点等 Win32 解析差异在面板与代理双端拒绝。
/// </summary>
public static class ServerPathPolicy
{
    public const int MaxPathLength = 1024;

    public static string Normalize(string? path)
    {
        // 不裁剪首尾空白：Linux 文件名可以带空格，裁剪会悄悄访问到另一个文件。
        var value = path ?? string.Empty;

        if (value.Length == 0 || value == "/" || value == "." || value == "\\" || string.IsNullOrWhiteSpace(value))
        {
            return "/";
        }

        if (value.Length > MaxPathLength)
        {
            throw BusinessErrorException.InvalidField(
                "file_path_too_long",
                "path",
                $"路径长度不能超过 {MaxPathLength} 个字符。");
        }

        // Windows UNC（\\server\share）的网络前缀必须在统一分隔符后保留，
        // 否则 \\server\share 会被折叠成 /server/share，代理无法访问。
        var isUnc = value.Length >= 2
                    && IsSeparator(value[0])
                    && IsSeparator(value[1]);

        var unified = value.Replace('\\', '/');
        var absolute = unified.StartsWith('/');
        var segments = unified.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0)
        {
            if (!absolute)
            {
                throw BusinessErrorException.InvalidField(
                    "file_path_invalid",
                    "path",
                    "路径必须是绝对路径。");
            }

            return "/";
        }

        // 盘符前缀（C:）单独保留，其余段按逐段规则校验；仅无前导 / 的写法才是盘符路径。
        var drivePrefix = string.Empty;
        var start = 0;

        if (!isUnc && !absolute && IsDrive(segments[0]))
        {
            drivePrefix = segments[0].ToUpperInvariant();
            start = 1;
        }
        else if (!absolute)
        {
            throw BusinessErrorException.InvalidField(
                "file_path_invalid",
                "path",
                "路径必须是绝对路径。");
        }

        for (var index = start; index < segments.Length; index++)
        {
            ValidateSegment(segments[index]);
        }

        if (drivePrefix.Length > 0)
        {
            var tail = segments[start..];
            return tail.Length == 0 ? drivePrefix : drivePrefix + "/" + string.Join('/', tail);
        }

        var prefix = isUnc ? "//" : "/";
        return prefix + string.Join('/', segments);
    }

    /// <summary>写操作路径必须非空，且不能是文件系统根或盘符根。</summary>
    public static string RequireWritablePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw BusinessErrorException.InvalidField(
                "file_path_invalid",
                "path",
                "路径不能为空。");
        }

        var normalized = Normalize(path);

        if (IsRoot(normalized))
        {
            throw BusinessErrorException.Invalid("file_path_invalid", "不允许对根目录执行写操作。");
        }

        return normalized;
    }

    public static bool IsRoot(string normalized)
        => normalized == "/" || (normalized.Length == 2 && IsDrive(normalized));

    private static bool IsDrive(string segment)
        => segment.Length == 2 && char.IsAsciiLetter(segment[0]) && segment[1] == ':';

    private static bool IsSeparator(char value) => value is '\\' or '/';

    /// <summary>
    /// 拒绝 Win32 会重新解释的写法：尾随空格/点、段内冒号、保留设备名。
    /// 这些在 Linux 上虽然合法，但路径会同时下发给代理，统一拒绝换来可预测的行为。
    /// </summary>
    private static void ValidateSegment(string segment)
    {
        if (segment is "." or "..")
        {
            throw BusinessErrorException.Invalid(
                "file_path_invalid",
                "路径不允许包含相对目录片段。");
        }

        if (segment.Length == 0)
        {
            return;
        }

        if (segment[^1] is ' ' or '.')
        {
            throw BusinessErrorException.Invalid(
                "file_path_invalid",
                "路径段不允许以空格或点结尾。");
        }

        if (segment.Any(char.IsControl))
        {
            throw BusinessErrorException.Invalid(
                "file_path_invalid",
                "路径段不允许包含控制字符。");
        }

        if (segment.Contains(':'))
        {
            throw BusinessErrorException.Invalid(
                "file_path_invalid",
                "路径段不允许包含冒号。");
        }

        if (IsReservedDeviceName(segment))
        {
            throw BusinessErrorException.Invalid(
                "file_path_invalid",
                "路径不允许使用 Windows 保留设备名。");
        }
    }

    private static bool IsReservedDeviceName(string segment)
    {
        var dot = segment.IndexOf('.');
        var name = (dot >= 0 ? segment[..dot] : segment).TrimEnd(' ').ToUpperInvariant();

        return name switch
        {
            "CON" or "PRN" or "AUX" or "NUL" => true,
            _ => name.Length == 4
                 && (name.StartsWith("COM", StringComparison.Ordinal)
                     || name.StartsWith("LPT", StringComparison.Ordinal))
                 && char.IsAsciiDigit(name[3]),
        };
    }
}
