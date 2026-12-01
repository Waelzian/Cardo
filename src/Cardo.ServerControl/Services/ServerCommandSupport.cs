using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>命令服务的校验、JSON 读取与响应映射。</summary>
internal static class ServerCommandSupport
{
    public const int MaxOutputLength = 16384;

    public static string ValidateAction(string? value)
    {
        var action = (value ?? string.Empty).Trim();

        if (!ServerActions.IsValid(action))
        {
            throw BusinessErrorException.InvalidField(
                "command_action_invalid",
                "action",
                "动作不在允许的白名单内。");
        }

        return action;
    }

    public static string RequireTarget(string? value)
    {
        var target = (value ?? string.Empty).Trim();

        if (target.Length is 0 or > 255)
        {
            throw BusinessErrorException.InvalidField(
                "command_target_invalid",
                "target",
                "目标必须为 1 到 255 个字符。");
        }

        return target;
    }

    public static IReadOnlyList<string> ReadList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    public static ServerCommandResponse ToResponse(ServerCommand command)
        => new(
            command.Id,
            command.ServerId,
            command.Action,
            command.Target,
            command.Status,
            command.ApprovalRequired,
            command.RequestedByUserId,
            command.RequestedByName,
            command.RequestedAt,
            command.ApprovedByUserId,
            command.ApprovedByName,
            command.ApprovedAt,
            command.StartedAt,
            command.CompletedAt,
            command.ExitCode,
            command.Output,
            command.Error,
            command.Reason);
}
