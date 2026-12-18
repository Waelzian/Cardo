using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>服务器响应映射与字段规范化。</summary>
public sealed partial class ServerManagementService
{
    private static ServerResponse ToResponse(
        ServerNode server,
        ServerAgentSnapshot? agent)
    {
        var status = agent is null
            ? null
            : new ServerAgentStatusResponse(
                !agent.IsOnline || server.Status != ServerStatuses.Active
                    ? "offline"
                    : string.IsNullOrWhiteSpace(agent.LastError) ? "online" : "degraded",
                agent.AgentVersion,
                agent.Os,
                agent.Arch,
                agent.Kernel,
                agent.CpuCores,
                agent.MemoryTotalBytes,
                agent.HostInstance,
                ServerTime.ToOffset(agent.ConnectedAt),
                ServerTime.ToOffset(agent.LastHeartbeatAt),
                agent.LastError,
                agent.ReportIntervalSeconds,
                ServerCommandSupport.ReadList(agent.FilesRoots),
                ServerCapabilityMapping.Available(agent.Capabilities, agent.CapabilityManifest),
                agent.DockerAvailable,
                agent.DockerVersion,
                agent.DockerApiVersion,
                agent.DockerOs,
                ServerCapabilitySupport.Parse(agent.CapabilityManifest));

        return new ServerResponse(
            server.Id,
            server.Name,
            server.Hostname,
            server.DisplayAddress,
            server.PrivateIp,
            server.TunnelIp,
            server.PublicIp,
            FromJson(server.Tags),
            server.ReadOnly,
            server.MaintenanceMode,
            server.FilesEnabled,
            server.TerminalEnabled,
            FromJson(server.ApprovalActions),
            server.Status,
            server.CreatedAt,
            server.UpdatedAt,
            status);
    }

    private static string RequireName(string? value)
    {
        var name = (value ?? string.Empty).Trim();

        if (name.Length is 0 or > 100)
        {
            throw BusinessErrorException.InvalidField(
                "server_name_invalid",
                "name",
                "服务器名称长度必须在 1 到 100 之间。");
        }

        return name;
    }

    private static string Hash(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    /// <summary>省略审批动作时使用推荐默认值；显式空数组表示全部免审批，不得回退。</summary>
    private static IReadOnlyList<string> DefaultApprovals(IReadOnlyList<string>? values)
        => values ?? ServerActions.DefaultApprovals;

    private static string ToJson(IReadOnlyList<string>? values)
        => JsonSerializer.Serialize(values ?? []);

    private static IReadOnlyList<string> FromJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(value) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
