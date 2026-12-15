using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>实例输入的规范化与校验；不访问数据库。</summary>
public static class GatewayInstanceRules
{
    public static string RequireName(string? value)
    {
        var name = (value ?? string.Empty).Trim();

        if (name.Length is 0 or > 100)
        {
            throw BusinessErrorException.Invalid(
                "invalid_instance_name",
                "实例名不能为空且不能超过 100 个字符。");
        }

        return name;
    }

    public static string RequireRole(string? value, string defaultRole)
    {
        var role = string.IsNullOrWhiteSpace(value)
            ? defaultRole
            : value.Trim().ToLowerInvariant();

        if (!GatewayInstanceRoles.IsValid(role))
        {
            throw BusinessErrorException.Invalid("invalid_instance_role", "实例角色只能是 primary 或 member。");
        }

        return role;
    }

    public static string RequireAgentMode(string? value)
    {
        var mode = string.IsNullOrWhiteSpace(value)
            ? GatewayAgentModes.None
            : value.Trim().ToLowerInvariant();

        if (!GatewayAgentModes.IsValid(mode))
        {
            throw BusinessErrorException.Invalid(
                "invalid_agent_mode",
                "Agent 模式只能是 external、sidecar 或 none。");
        }

        return mode;
    }

    public static void ValidatePortRange(int? start, int? end)
    {
        if (start is null && end is null)
        {
            return;
        }

        if (start is null || end is null || start is < 1 or > 65535 || end is < 1 or > 65535 || start > end)
        {
            throw BusinessErrorException.Invalid(
                "invalid_stream_port_range",
                "四层端口段必须是合法的起止端口（1-65535，起始不大于结束）。");
        }
    }

    public static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        return text.Length <= max ? text : text[..max];
    }
}
