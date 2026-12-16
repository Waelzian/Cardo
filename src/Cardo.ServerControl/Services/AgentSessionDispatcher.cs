using Cardo.Agent.V1;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Cardo.ServerControl.Services;

/// <summary>把代理流中的消息路由到挂起请求、流式订阅与业务服务。</summary>
public sealed partial class AgentSessionDispatcher(
    IServiceScopeFactory scopeFactory,
    ServerAgentSessionHub hub,
    ServerAgentPresenceBuffer presence,
    ServerAgentCapabilityBuffer capabilities,
    IOptions<ServerOptions> serverOptions,
    IOptionsMonitor<ServerTelemetryOptions> telemetryOptions,
    IClock clock,
    ILogger<AgentSessionDispatcher> logger)
{
    public async Task DispatchAsync(
        AgentConnection connection,
        AgentMessage message,
        CancellationToken cancellationToken)
    {
        switch (message.PayloadCase)
        {
            case AgentMessage.PayloadOneofCase.Hello:
                await OnHelloAsync(connection, message.Hello, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.SessionHeartbeat:
                await OnSessionHeartbeatAsync(connection, message.SessionHeartbeat, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.CapabilityReport:
                OnCapabilityReport(connection.ServerId, message.CapabilityReport);
                break;

            case AgentMessage.PayloadOneofCase.Inventory:
                await OnInventoryAsync(connection, message, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.CommandResult:
                connection.CompletePending(message.CommandResult.CommandId, message);
                await HandleCommandResultAsync(connection.ServerId, message.CommandResult, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.ContainerLogs:
                await connection.DeliverToStreamAsync(
                    message.ContainerLogs.RequestId,
                    message,
                    cancellationToken);
                if (message.ContainerLogs.Eof)
                {
                    connection.CompleteStream(message.ContainerLogs.RequestId);
                }

                break;

            case AgentMessage.PayloadOneofCase.TerminalOutput:
                await connection.DeliverToStreamAsync(
                    message.TerminalOutput.SessionId,
                    message,
                    cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.TerminalClosed:
                // 终端字节走 bulk；关闭通知仍走控制流，投递给对应的 bulk 流读端。
                connection.Bulk?.DeliverControl(message.TerminalClosed.SessionId, message);
                break;

            case AgentMessage.PayloadOneofCase.TerminalInputDropped:
                logger.LogDebug(
                    "终端 {SessionId} 因背压丢弃输入 {Count} 次。",
                    message.TerminalInputDropped.SessionId,
                    message.TerminalInputDropped.Count);
                break;

            case AgentMessage.PayloadOneofCase.FileList:
                connection.CompletePending(message.FileList.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.FileChunk:
                await connection.DeliverToStreamAsync(
                    message.FileChunk.TransferId,
                    message,
                    cancellationToken);
                if (message.FileChunk.Eof || !string.IsNullOrWhiteSpace(message.FileChunk.Error))
                {
                    connection.CompleteStream(message.FileChunk.TransferId);
                }

                break;

            case AgentMessage.PayloadOneofCase.FileOp:
                connection.CompletePending(message.FileOp.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.FileRead:
                connection.CompletePending(message.FileRead.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.ProcessListResult:
                connection.CompletePending(message.ProcessListResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.ServiceDetailResult:
                connection.CompletePending(message.ServiceDetailResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.CronListResult:
                connection.CompletePending(message.CronListResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.CronSaveResult:
                connection.CompletePending(message.CronSaveResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.CronDeleteResult:
                connection.CompletePending(message.CronDeleteResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.ContainerOpsResult:
                connection.CompletePending(message.ContainerOpsResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.AgentUpdateResult:
                await OnUpdateResultAsync(connection.ServerId, message.AgentUpdateResult, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.AppPlanResult:
                await OnAppPlanResultAsync(connection.ServerId, message.AppPlanResult, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.AppInspectionResult:
                connection.CompletePending(message.AppInspectionResult.RequestId, message);
                await OnAppInspectionResultAsync(
                    connection.ServerId,
                    message.AppInspectionResult,
                    cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.ConfigApplied:
                connection.MarkAppliedConfig(message.ConfigApplied.ConfigVersion);
                break;

            case AgentMessage.PayloadOneofCase.AgentError:
                logger.LogWarning(
                    "代理上报错误 {Code}（{RequestId}）：{Message}",
                    message.AgentError.Code,
                    message.AgentError.RequestId,
                    message.AgentError.Message);

                // 下载/日志等 bulk 流没有挂起请求，按 requestId 立即终止对应流。
                connection.Bulk?.FailStream(
                    message.AgentError.RequestId,
                    string.IsNullOrWhiteSpace(message.AgentError.Code)
                        ? "agent_error"
                        : message.AgentError.Code,
                    string.IsNullOrWhiteSpace(message.AgentError.Message)
                        ? "服务器代理上报错误。"
                        : message.AgentError.Message);

                connection.CompletePending(
                    message.AgentError.RequestId,
                    message);
                break;
        }
    }
}
