using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerCronService
{
    private static readonly (int Min, int Max)[] CronFieldRanges =
    [
        (0, 59),
        (0, 23),
        (1, 31),
        (1, 12),
        (0, 7),
    ];

    private static void EnsureWritable(ServerNode server)
    {
        if (server.Status != ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止修改定时任务。");
        }

        if (server.ReadOnly)
        {
            throw BusinessErrorException.Conflict("read_only", "服务器处于只读模式，禁止修改定时任务。");
        }
    }

    private static string RequireText(string? value, string field, string label, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();

        if (text.Length is 0 || text.Length > maxLength || text.Any(char.IsControl))
        {
            throw BusinessErrorException.InvalidField(
                "validation_failed",
                field,
                $"{label}必须为 1 到 {maxLength} 个字符且不能包含控制字符。");
        }

        return text;
    }

    private static string RequireCronId(string? value, bool generate)
    {
        var id = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (id.Length == 0 && generate)
        {
            return Guid.NewGuid().ToString("N");
        }

        if (id.Length is < 8 or > 64 || id[0] == '-' || id[^1] == '-')
        {
            throw BusinessErrorException.InvalidField(
                "validation_failed",
                "id",
                "cron 任务 ID 必须为 8 到 64 个字符且不能以连字符开头或结尾。");
        }

        foreach (var character in id)
        {
            if ((character >= 'a' && character <= 'z')
                || (character >= '0' && character <= '9')
                || character == '-')
            {
                continue;
            }

            throw BusinessErrorException.InvalidField(
                "validation_failed",
                "id",
                "cron 任务 ID 只能包含小写字母、数字与连字符。");
        }

        return id;
    }

    private static string RequireSchedule(string? value)
    {
        var schedule = (value ?? string.Empty).Trim();
        var fields = schedule.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        if (fields.Length != 5)
        {
            throw BusinessErrorException.InvalidField(
                "cron_schedule_invalid",
                "schedule",
                "cron 表达式必须包含 5 段（分 时 日 月 周）。");
        }

        for (var index = 0; index < fields.Length; index++)
        {
            if (fields[index].Length > 32)
            {
                throw InvalidSchedule("cron 表达式字段过长。");
            }

            var range = CronFieldRanges[index];
            ValidateCronField(fields[index], range.Min, range.Max);
        }

        return string.Join(' ', fields);
    }

    private static void ValidateCronField(string field, int minValue, int maxValue)
    {
        foreach (var item in field.Split(','))
        {
            if (item.Length == 0)
            {
                throw InvalidSchedule("cron 表达式包含空的列表项。");
            }

            var parts = item.Split('/');
            if (parts.Length > 2)
            {
                throw InvalidSchedule("cron 表达式步长语法不合法。");
            }

            if (parts.Length == 2
                && (!TryParseCronNumber(parts[1], out var step) || step <= 0 || step > maxValue))
            {
                throw InvalidSchedule("cron 表达式步长必须是范围内的正整数。");
            }

            var basePart = parts[0];
            if (basePart == "*")
            {
                continue;
            }

            if (basePart.Contains('-'))
            {
                var bounds = basePart.Split('-');
                if (bounds.Length != 2
                    || !TryParseCronNumber(bounds[0], out var start)
                    || !TryParseCronNumber(bounds[1], out var end)
                    || start < minValue
                    || end > maxValue
                    || start > end)
                {
                    throw InvalidSchedule("cron 表达式范围不合法。");
                }

                continue;
            }

            if (!TryParseCronNumber(basePart, out var number)
                || number < minValue
                || number > maxValue)
            {
                throw InvalidSchedule("cron 表达式数值超出范围。");
            }
        }
    }

    private static bool TryParseCronNumber(string value, out int number)
    {
        number = 0;
        if (value.Length is 0 or > 4)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return int.TryParse(value, out number);
    }

    private static BusinessErrorException InvalidSchedule(string message)
        => BusinessErrorException.InvalidField("cron_schedule_invalid", "schedule", message);

    private static string RequireCommand(string? value)
    {
        var command = (value ?? string.Empty).Trim();

        if (command.Length is 0 or > 1024 || command.Contains('\n') || command.Contains('\r'))
        {
            throw BusinessErrorException.InvalidField(
                "cron_command_invalid",
                "command",
                "命令必须为 1 到 1024 个字符且不能包含换行。");
        }

        return command;
    }
}
