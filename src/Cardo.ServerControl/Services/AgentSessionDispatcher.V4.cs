using Cardo.Agent.V1;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

public sealed partial class AgentSessionDispatcher
{
    private Task OnSessionHeartbeatAsync(
        AgentConnection connection,
        SessionHeartbeat heartbeat,
        CancellationToken cancellationToken)
    {
        if (!connection.IsEstablished)
        {
            return Task.CompletedTask;
        }

        if (!string.IsNullOrWhiteSpace(heartbeat.SessionId)
            && !string.Equals(heartbeat.SessionId, connection.SessionId, StringComparison.Ordinal))
        {
            logger.LogWarning(
                "代理 {ServerId} 心跳 session_id 不匹配，已忽略。",
                connection.ServerId);
            return Task.CompletedTask;
        }

        if (!connection.TouchHeartbeat(heartbeat.Seq, out _))
        {
            return Task.CompletedTask;
        }

        if (heartbeat.AppliedConfigVersion > 0)
        {
            connection.MarkAppliedConfig(heartbeat.AppliedConfigVersion);
        }

        if (connection.ConfigVersion > connection.AppliedConfigVersion
            && connection.PendingConfig is { } pending)
        {
            // 配置下发失败（队列满/瞬断）后由心跳补发最新版本。
            connection.TrySend(pending);
        }

        var now = clock.UtcNow;
        presence.Touch(connection.ServerId, now.UtcDateTime);
        connection.TrySend(new ServerMessage
        {
            SessionHeartbeatAck = new SessionHeartbeatAck
            {
                SessionId = connection.SessionId,
                Seq = heartbeat.Seq,
                ServerTimeUnixMs = now.ToUnixTimeMilliseconds(),
                ReceivedAtUnixMs = now.ToUnixTimeMilliseconds(),
            },
        });

        return Task.CompletedTask;
    }

    private void OnCapabilityReport(Guid serverId, CapabilityReport? report)
    {
        if (report is null)
        {
            return;
        }

        var observedTicks = report.ObservedAtUnixMs > 0
            ? Math.Clamp(report.ObservedAtUnixMs, 0, DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
            : clock.UtcNow.ToUnixTimeMilliseconds();
        var manifest = new ServerCapabilityManifest(
            report.SchemaVersion,
            (long)Math.Max(0, report.Revision),
            DateTimeOffset.FromUnixTimeMilliseconds(observedTicks),
            report.Capabilities.Select(entry => new ServerCapabilityEntry(
                TrimValue(entry.Name, 64) ?? "unknown",
                entry.Version,
                entry.Available,
                TrimValue(entry.ReasonCode, 64) ?? (entry.Available ? string.Empty : "unavailable"),
                TrimValue(entry.ReasonDetail, 512) ?? string.Empty,
                TrimValue(entry.FactsJson, 2048))).Take(64).ToList());

        if (!capabilities.TrySet(serverId, manifest))
        {
            logger.LogDebug(
                "代理 {ServerId} 能力清单 revision={Revision} 低于已保存版本，已忽略。",
                serverId,
                manifest.Revision);
            return;
        }

        logger.LogDebug(
            "代理 {ServerId} 能力清单更新：revision={Revision} observedAt={ObservedAt}",
            serverId,
            manifest.Revision,
            manifest.ObservedAt);
    }
}
