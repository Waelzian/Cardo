using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>进程、监听端口与单个 systemd unit 详情的按需查询；不落时序库。</summary>
public sealed class ServerHostInspectionService(CardoDbContext db, ServerAgentSessionHub hub)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async Task<ServerProcessListResponse> ListProcessesAsync(
        Guid serverId,
        int? limit,
        string? sortBy,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        if (server.Status != Cardo.Data.Entities.ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用。");
        }

        var requestId = Guid.NewGuid().ToString("N");
        var message = new ServerMessage
        {
            ProcessListRequest = new ProcessListRequest
            {
                RequestId = requestId,
                Limit = Math.Clamp(limit ?? 500, 1, 2000),
                Sort = string.Equals(sortBy, "memory", StringComparison.OrdinalIgnoreCase)
                    ? "memory"
                    : "cpu",
            },
        };

        var response = await hub.RequestAsync(serverId, requestId, message, Timeout, cancellationToken);
        if (response.PayloadCase != AgentMessage.PayloadOneofCase.ProcessListResult)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的进程列表。");
        }

        var result = response.ProcessListResult;
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            throw ServerHostSupport.MapAgentError(result.ErrorCode, result.Error);
        }

        return new ServerProcessListResponse(
            server.Id,
            result.CollectedAtUnix > 0
                ? DateTimeOffset.FromUnixTimeSeconds(result.CollectedAtUnix)
                : null,
            result.Processes
                .Select(item => new ServerProcessInfo(
                    item.Pid,
                    item.Ppid,
                    item.Name,
                    item.User,
                    Math.Round(item.CpuPercent, 1),
                    (long)item.MemoryBytes,
                    item.Command,
                    item.State))
                .ToList(),
            result.Ports
                .Select(item => new ServerListenPortInfo(
                    item.Protocol,
                    item.LocalAddress,
                    item.Port,
                    item.State,
                    item.Pid,
                    item.ProcessName))
                .ToList(),
            result.Truncated);
    }

    public async Task<ServerServiceDetailResponse> GetServiceDetailAsync(
        Guid serverId,
        string unit,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        if (server.Status != Cardo.Data.Entities.ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用。");
        }

        var name = (unit ?? string.Empty).Trim();
        if (!ServerCommandSupport.IsValidUnitName(name))
        {
            throw BusinessErrorException.InvalidField(
                "unit_invalid",
                "unit",
                "服务名必须为 1 到 255 个字符，且只能包含字母、数字与 . _ - @ :。");
        }

        var requestId = Guid.NewGuid().ToString("N");
        var message = new ServerMessage
        {
            ServiceDetailRequest = new ServiceDetailRequest
            {
                RequestId = requestId,
                Unit = name,
            },
        };

        var response = await hub.RequestAsync(serverId, requestId, message, Timeout, cancellationToken);
        if (response.PayloadCase != AgentMessage.PayloadOneofCase.ServiceDetailResult)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的服务详情。");
        }

        var result = response.ServiceDetailResult;
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            throw ServerHostSupport.MapAgentError(result.ErrorCode, result.Error);
        }

        return new ServerServiceDetailResponse(
            result.Name,
            result.Description,
            result.ActiveState,
            result.SubState,
            result.UnitFileState,
            result.MainPid,
            (long)result.MemoryCurrent,
            result.FragmentPath);
    }
}
