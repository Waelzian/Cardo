using System.Net.WebSockets;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

public sealed partial class TerminalSocketBridge
{
    private static string ResolveExitReason(
        CancellationTokenSource idle,
        bool agentClosed,
        bool clientClosed,
        CancellationToken cancellationToken)
    {
        if (idle.IsCancellationRequested)
        {
            return IdleTimeout;
        }

        if (agentClosed)
        {
            return "agent_closed";
        }

        if (clientClosed)
        {
            return "client_closed";
        }

        return cancellationToken.IsCancellationRequested ? "client_closed" : "socket_closed";
    }

    private static (string? LastError, bool Failed) ResolveOutcome(
        TerminalRecordingResult result,
        string? error,
        TerminalExitState exitState)
    {
        var agentReason = exitState.AgentReason;
        var reasonFailure = IsAgentFailureReason(agentReason);
        var recordingFailed = result.Error is not null;
        string? recordingError = !recordingFailed
            ? null
            : string.IsNullOrWhiteSpace(result.Error) ? "终端录制写入失败。" : result.Error;
        var failed = !string.IsNullOrWhiteSpace(error)
                     || recordingFailed
                     || reasonFailure;

        string? exitNote = exitState.ExitCode is { } exitCode && exitCode > 0
            ? string.IsNullOrWhiteSpace(agentReason)
                ? $"终端进程退出码 {exitCode}。"
                : $"终端进程退出码 {exitCode}（{agentReason}）。"
            : null;

        string? lastError = error
                            ?? recordingError
                            ?? (reasonFailure ? agentReason : null);

        if (exitNote is not null)
        {
            lastError = string.IsNullOrWhiteSpace(lastError)
                ? exitNote
                : $"{lastError} {exitNote}";
        }

        if (result.Truncated)
        {
            lastError = string.IsNullOrWhiteSpace(lastError)
                ? "录制达到上限，已截断。"
                : $"{lastError} 录制达到上限，已截断。";
        }

        return (lastError, failed);
    }

    private static bool IsAgentFailureReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return false;
        }

        return !string.Equals(reason, "agent_closed", StringComparison.OrdinalIgnoreCase)
               && !string.Equals(reason, "server_state_changed", StringComparison.OrdinalIgnoreCase)
               && !string.Equals(reason, "server_disabled", StringComparison.OrdinalIgnoreCase)
               && !string.Equals(reason, "client_closed", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<TerminalRecordingResult> FinishRecordingAsync(TerminalRecordingWriter recording)
    {
        try
        {
            return await recording.FinishAsync();
        }
        catch (Exception ex)
        {
            // FinishAsync 自身保证不抛；兜底仍返回带错误的失败结果，避免丢失局部统计。
            return new TerminalRecordingResult(0, string.Empty, false, ex.GetBaseException().Message);
        }
    }

    private Task PersistOpenFailureAsync(
        ServerTerminalSession session,
        string closeReason,
        Exception exception,
        string? ipAddress = null)
        => PersistAsync(
            session,
            new TerminalRecordingResult(0, string.Empty, false),
            closeReason,
            exception.GetBaseException().Message,
            null,
            null,
            true,
            ipAddress);

    private async Task PersistAsync(
        ServerTerminalSession session,
        TerminalRecordingResult result,
        string exitReason,
        string? lastError,
        int? exitCode,
        string? agentReason,
        bool failed,
        string? ipAddress = null)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            var row = await db.ServerTerminalSessions.FirstOrDefaultAsync(
                x => x.Id == session.Id);

            await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);

            if (row is not null)
            {
                var wasClosed = row.Status == ServerTerminalStatuses.Closed;
                row.Status = ServerTerminalStatuses.Closed;
                row.EndedAt ??= clock.UtcNow;
                row.BytesRecorded = result.Bytes;
                row.RecordingSha256 = result.Sha256;
                row.LastError = lastError ?? row.LastError;
                row.CloseReason = wasClosed && !string.IsNullOrWhiteSpace(row.CloseReason)
                    ? row.CloseReason
                    : exitReason;
                await db.SaveChangesAsync(CancellationToken.None);
            }

            var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();
            await audit.WriteAsync(
                "server.terminal.close",
                session.OpenedByUserId,
                session.OpenedByName,
                "server",
                session.ServerId.ToString(),
                JsonSerializer.Serialize(new
                {
                    session.Id,
                    result.Bytes,
                    result.Sha256,
                    result.Truncated,
                    exitReason,
                    exitCode,
                    reason = agentReason,
                    error = lastError,
                }),
                ipAddress,
                CancellationToken.None,
                result: failed ? "failure" : "success");

            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "更新终端会话 {SessionId} 收尾状态失败，交由对账任务收敛。", session.Id);
        }
    }

    private void CloseStreamQuietly(Guid serverId, string key, BulkStream stream)
    {
        try
        {
            hub.CloseStream(serverId, key, stream);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "关闭终端 bulk 流失败：{SessionId}", key);
        }
    }

    private async Task SendCloseQuietlyAsync(Guid serverId, string key, string reason)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        try
        {
            await hub.SendAsync(serverId, new ServerMessage
            {
                TerminalClose = new TerminalClose { SessionId = key, Reason = reason },
            }, timeout.Token);
        }
        catch (Exception)
        {
            // 代理已离线或队列已满，会话会随连接断开在代理侧结束。
        }
    }

    private async Task CloseQuietlyAsync(
        WebSocket socket,
        WebSocketCloseStatus status,
        string description)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var entered = false;

        try
        {
            await _sendGate.WaitAsync(timeout.Token);
            entered = true;

            if (socket.State == WebSocketState.Open)
            {
                await socket.CloseAsync(status, description, timeout.Token);
            }
            else if (socket.State == WebSocketState.CloseReceived)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, description, timeout.Token);
            }
        }
        catch (Exception)
        {
            try
            {
                socket.Abort();
            }
            catch
            {
                // 关闭失败后兜底中止底层连接。
            }
        }
        finally
        {
            if (entered)
            {
                _sendGate.Release();
            }
        }
    }

    private static async Task<Exception?> ObserveAsync(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private async Task SendFrameAsync(
        WebSocket socket,
        ReadOnlyMemory<byte> data,
        WebSocketMessageType messageType,
        CancellationToken cancellationToken)
    {
        await _sendGate.WaitAsync(cancellationToken);
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                await socket.SendAsync(data, messageType, true, cancellationToken);
            }
        }
        finally
        {
            _sendGate.Release();
        }
    }
}
