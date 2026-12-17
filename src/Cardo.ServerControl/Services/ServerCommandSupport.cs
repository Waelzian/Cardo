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

    /// <summary>校验并规范化动作参数；未声明为参数化的动作一律拒绝携带参数。</summary>
    public static string? NormalizeParameters(string action, string? parametersJson)
    {
        var raw = (parametersJson ?? string.Empty).Trim();

        if (!ServerActions.Parameterized.Contains(action, StringComparer.Ordinal))
        {
            if (raw.Length > 0)
            {
                throw BusinessErrorException.InvalidField(
                    "command_parameters_invalid",
                    "parametersJson",
                    "该动作不接受参数。");
            }

            return null;
        }

        if (raw.Length > 2000)
        {
            throw BusinessErrorException.InvalidField(
                "command_parameters_invalid",
                "parametersJson",
                "参数长度不能超过 2000 个字符。");
        }

        if (string.Equals(action, ServerActions.ProcessSignal, StringComparison.Ordinal))
        {
            return NormalizeSignalParameters(raw);
        }

        return raw.Length == 0 ? null : raw;
    }

    private static string NormalizeSignalParameters(string raw)
    {
        var signal = "SIGTERM";

        if (raw.Length > 0)
        {
            try
            {
                using var document = JsonDocument.Parse(raw);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new JsonException();
                }

                if (document.RootElement.TryGetProperty("signal", out var value)
                    && value.ValueKind == JsonValueKind.String)
                {
                    signal = (value.GetString() ?? string.Empty).Trim().ToUpperInvariant();
                }
            }
            catch (JsonException)
            {
                throw BusinessErrorException.InvalidField(
                    "command_parameters_invalid",
                    "parametersJson",
                    "参数必须是 JSON 对象。");
            }
        }

        if (!ServerActions.AllowedSignals.Contains(signal, StringComparer.Ordinal))
        {
            throw BusinessErrorException.InvalidField(
                "command_parameters_invalid",
                "parametersJson",
                "只允许 SIGTERM、SIGKILL、SIGHUP、SIGINT。");
        }

        return JsonSerializer.Serialize(new { signal });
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

    /// <summary>幂等重放时确认已存命令与本次请求内容一致。</summary>
    public static bool MatchesCommandRequest(
        ServerCommand existing,
        string action,
        string target,
        string? reason,
        string? parametersJson)
        => string.Equals(existing.Action, action, StringComparison.Ordinal)
           && string.Equals(existing.Target, target, StringComparison.Ordinal)
           && string.Equals(existing.Reason ?? string.Empty, reason ?? string.Empty, StringComparison.Ordinal)
           && string.Equals(existing.ParametersJson ?? string.Empty, parametersJson ?? string.Empty, StringComparison.Ordinal);

    public static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    /// <summary>
    /// 保留原始申请原因，把审批/执行说明作为独立段落追加。
    /// 命令的 Reason 列没有长度约束，拒绝理由不会再覆盖申请人填写的依据。
    /// </summary>
    public static string? WithDecisionNote(string? reason, string? note)
    {
        var appended = Trim(note, 500);

        if (appended is null)
        {
            return reason;
        }

        return string.IsNullOrWhiteSpace(reason) ? appended : $"{reason}\n---\n{appended}";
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
            command.Reason,
            command.ParametersJson);
}
