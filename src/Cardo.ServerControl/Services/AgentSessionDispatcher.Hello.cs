using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.ServerControl.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

public sealed partial class AgentSessionDispatcher
{
    private async Task OnHelloAsync(
        AgentConnection connection,
        SessionHello hello,
        CancellationToken cancellationToken)
    {
        if (hello.ProtocolVersion < 2)
        {
            await RejectAsync(connection, "unsupported_version", cancellationToken);
            return;
        }

        if (hello.Roles.Count > 0
            && !hello.Roles.Contains("server", StringComparer.OrdinalIgnoreCase))
        {
            await RejectAsync(connection, "role_mismatch", cancellationToken);
            return;
        }

        var readOnly = true;
        var filesEnabled = false;
        var terminalEnabled = false;
        var configVersion = 1UL;
        var serverLoaded = false;
        var serverFound = false;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            var server = await db.Servers
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == connection.ServerId && x.DeletedAt == null, cancellationToken);
            serverLoaded = true;

            if (server is not null)
            {
                serverFound = true;
                readOnly = server.ReadOnly || server.Status != Data.Entities.ServerStatuses.Active;
                filesEnabled = server.FilesEnabled;
                terminalEnabled = server.TerminalEnabled;
                configVersion = Math.Max(1, (ulong)server.UpdatedAt.ToUnixTimeMilliseconds());
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "读取服务器 {ServerId} 会话配置失败，按只读下发。", connection.ServerId);
        }

        if (serverLoaded && !serverFound)
        {
            await RejectAsync(connection, "server_not_found", cancellationToken);
            return;
        }

        if (hello.CapabilityReport is not null)
        {
            OnCapabilityReport(connection.ServerId, hello.CapabilityReport);
        }

        string updatePublicKey;
        await using (var keyScope = scopeFactory.CreateAsyncScope())
        {
            var keys = keyScope.ServiceProvider.GetRequiredService<AgentUpdateKeyService>();
            updatePublicKey = (await keys.GetAsync(cancellationToken)).PublicKeyBase64;
        }

        var heartbeatSeconds = Math.Clamp(serverOptions.Value.HeartbeatIntervalSeconds, 3, 300);
        var telemetry = telemetryOptions.CurrentValue;
        var protocolVersion = hello.ProtocolVersion >= 4 ? 4 : 3;
        var sessionId = Guid.NewGuid().ToString("N");
        var agentInstanceId = string.IsNullOrWhiteSpace(hello.AgentInstanceId)
            ? sessionId
            : TrimValue(hello.AgentInstanceId, 128)!;
        var now = clock.UtcNow;

        connection.Peer = new ServerAgentPeer(
            TrimValue(hello.AgentVersion, 50) ?? string.Empty,
            TrimValue(hello.Os, 50) ?? string.Empty,
            TrimValue(hello.Arch, 50) ?? string.Empty,
            hello.Capabilities.Take(64).Select(x => TrimValue(x, 64)).OfType<string>().ToList());
        connection.ConfigVersion = configVersion;

        await connection.SendAsync(new ServerMessage
        {
            Ack = new SessionAck
            {
                ServerTimeUnix = now.ToUnixTimeSeconds(),
                ReadOnly = readOnly,
                FilesEnabled = filesEnabled,
                TerminalEnabled = terminalEnabled,
                ConfigVersion = configVersion,
                UpdatePublicKey = updatePublicKey,
                ProtocolVersion = protocolVersion,
                SessionId = sessionId,
                HeartbeatSeconds = heartbeatSeconds,
                HeartbeatIntervalMs = heartbeatSeconds * 1_000,
                TelemetrySampleIntervalMs = Math.Clamp(telemetry.DefaultSampleIntervalMs, 1_000, 60_000),
                TelemetryReportIntervalMs = Math.Clamp(telemetry.DefaultReportIntervalMs, 1_000, 60_000),
                TelemetryPolicyRevision = 1,
                MaxBatchSamples = Math.Clamp(telemetry.MaxBatchSamples, 1, 240),
            },
        }, cancellationToken);

        connection.Establish(sessionId, protocolVersion, heartbeatSeconds * 1_000, agentInstanceId);
        hub.Promote(connection);
        presence.Touch(connection.ServerId, now.UtcDateTime);

        await using (var updateScope = scopeFactory.CreateAsyncScope())
        {
            var updates = updateScope.ServiceProvider.GetRequiredService<AgentUpdateService>();
            await updates.HandleHelloAsync(connection.ServerId, hello.AgentVersion, cancellationToken);
        }

        await using var commandScope = scopeFactory.CreateAsyncScope();
        var commands = commandScope.ServiceProvider.GetRequiredService<ServerCommandService>();
        await commands.DispatchQueuedAsync(connection.ServerId, cancellationToken);

        // 应用部署与命令一样在 Hello 后补发；Apps 未装配时桥接器不存在。
        if (commandScope.ServiceProvider.GetService<IAppDeploymentBridge>() is { } bridge)
        {
            try
            {
                await bridge.ResumeAsync(connection.ServerId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "恢复服务器 {ServerId} 的待执行应用部署失败。", connection.ServerId);
            }
        }
    }

    private static async Task RejectAsync(
        AgentConnection connection,
        string reason,
        CancellationToken cancellationToken)
    {
        try
        {
            await connection.SendAsync(new ServerMessage
            {
                SessionTerminate = new SessionTerminate { Reason = reason },
            }, cancellationToken);
        }
        finally
        {
            connection.MarkTerminationRequested();
            connection.RequestAbort?.Invoke();
        }
    }

    private static string? TrimValue(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
