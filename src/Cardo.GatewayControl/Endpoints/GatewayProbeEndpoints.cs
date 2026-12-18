using System.Diagnostics;
using System.Net.Sockets;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Endpoints;

public sealed record GatewayTargetProbeRequest(string Host, int Port, int? TimeoutMs = null);

public static class GatewayProbeEndpoints
{
    public static void MapGatewayProbeEndpoints(this IEndpointRouteBuilder app)
    {
        // 仅用于本机/运维排查静态默认地址，只读；部署级探测走部署端点（写入健康与目录）。
        app.MapGet("/api/control/gateway/probe", ProbeAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformAdmin));

        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/probe-target", ProbeTargetAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));
    }

    private static async Task<IResult> ProbeAsync(
        IGatewayDataPlane plane,
        Microsoft.Extensions.Options.IOptionsMonitor<ApisixOptions> options,
        CancellationToken cancellationToken)
    {
        var access = options.CurrentValue;
        var connection = new ApisixConnection(access.AdminUrl, access.AdminKey, access.AdminKey);
        return Results.Ok(await plane.ProbeAsync(connection, DataPlaneKey.Admin, cancellationToken));
    }

    private static async Task<IResult> ProbeTargetAsync(
        Guid deploymentId,
        GatewayTargetProbeRequest request,
        CardoDbContext db,
        DeploymentService deployments,
        GatewayAgentSessionHub sessionHub,
        GatewayAgentRelay relay,
        CancellationToken cancellationToken)
    {
        var host = (request.Host ?? string.Empty).Trim();
        if (host.Length == 0 || host.Length > 253 || host.Any(char.IsWhiteSpace) || host.Any(char.IsControl))
        {
            throw BusinessErrorException.InvalidField("invalid_host", "host", "目标主机地址不合法。");
        }

        if (request.Port is < 1 or > 65535)
        {
            throw BusinessErrorException.InvalidField("invalid_port", "port", "目标端口必须在 1-65535。");
        }

        _ = await deployments.FindAsync(deploymentId, cancellationToken);

        var agentIds = await db.GatewayInstances
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId
                        && x.Enabled
                        && x.DeletedAt == null
                        && x.Agent != null
                        && x.Agent.RevokedAt == null)
            .OrderBy(x => x.Role == GatewayInstanceRoles.Primary ? 0 : 1)
            .ThenBy(x => x.CreatedAt)
            .Select(x => x.Agent!.Id)
            .ToListAsync(cancellationToken);

        var onlineAgentId = agentIds.FirstOrDefault(sessionHub.IsOnline);
        var timeoutMs = Math.Clamp(request.TimeoutMs ?? 3000, 200, 5000);

        if (onlineAgentId != Guid.Empty)
        {
            var agentResult = await relay.ProbeNetworkAsync(onlineAgentId, host, request.Port, timeoutMs, cancellationToken);
            return Results.Ok(agentResult);
        }

        var stopwatch = Stopwatch.StartNew();
        using var tcp = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(timeoutMs));
        try
        {
            await tcp.ConnectAsync(host, request.Port, timeout.Token);
            stopwatch.Stop();
            return Results.Ok(new NetworkProbeResult(true, stopwatch.ElapsedMilliseconds, null, "control-plane"));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return Results.Ok(new NetworkProbeResult(
                false,
                stopwatch.ElapsedMilliseconds,
                ex is OperationCanceledException ? "连接超时。" : ex.Message,
                "control-plane"));
        }
    }
}
