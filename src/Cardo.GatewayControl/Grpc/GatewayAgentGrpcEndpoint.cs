using System.Threading.Channels;
using Cardo.Agent.V1;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Services;
using Cardo.Shared.Abstractions;
using Grpc.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Grpc;

/// <summary>
/// 网关代理 gRPC Session 与证书续期端点。认证由 Host 的 AgentControlGrpcRouter 负责，
/// 本类只处理已通过 mTLS 身份校验的网关代理协议。
/// </summary>
public sealed partial class GatewayAgentGrpcEndpoint(
    IServiceScopeFactory scopeFactory,
    GatewayAgentSessionHub sessions,
    ILogger<GatewayAgentGrpcEndpoint> logger)
{
    public async Task SessionAsync(
        IAsyncStreamReader<AgentMessage> requestStream,
        IServerStreamWriter<ServerMessage> responseStream,
        ServerCallContext context,
        Guid agentId)
    {
        if (!await requestStream.MoveNext(context.CancellationToken))
        {
            return;
        }

        var first = requestStream.Current;
        if (first.PayloadCase != AgentMessage.PayloadOneofCase.Hello || first.Hello is null)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "网关代理首条消息必须是 SessionHello。"));
        }

        var hello = first.Hello;
        if (!hello.Roles.Contains("gateway", StringComparer.OrdinalIgnoreCase))
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "SessionHello.roles 缺少 gateway。"));
        }

        if (hello.ProtocolVersion < 3)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, "网关代理协议版本过低，需要 protocolVersion 3。"));
        }

        if (!string.IsNullOrWhiteSpace(hello.AgentId)
            && (!Guid.TryParse(hello.AgentId, out var claimed) || claimed != agentId))
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "agent_id 与证书身份不一致。"));
        }

        GatewaySessionOpenResult opened;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
            opened = await service.OpenSessionAsync(
                agentId,
                hello.AgentVersion,
                hello.Os,
                hello.Arch,
                hello.RuntimeManifest,
                hello.ConfigRevision,
                context.CancellationToken);
        }
        catch (BusinessErrorException ex)
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, ex.Message));
        }

        var ack = new ServerMessage { Ack = BuildAck(opened) };

        if (opened.AgentStatus == Data.Entities.GatewayAgentStatuses.Draining)
        {
            await responseStream.WriteAsync(ack, context.CancellationToken);
            return;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        var connection = sessions.Register(agentId, opened.SessionId);
        connection.RequestAbort = linked.Cancel;

        await responseStream.WriteAsync(ack, linked.Token);

        var pump = Task.Run(() => PumpOutboundAsync(connection, responseStream, linked), CancellationToken.None);
        var commandPump = Task.Run(() => PumpCommandsAsync(agentId, connection, linked.Token), CancellationToken.None);

        try
        {
            await foreach (var message in requestStream.ReadAllAsync(linked.Token))
            {
                try
                {
                    await HandleMessageAsync(agentId, connection, message, linked.Token);
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "处理网关代理 {AgentId} 的协议消息失败。", agentId);
                }
            }
        }
        catch (Exception ex) when (ex is RpcException or OperationCanceledException or IOException)
        {
            // 客户端断线或流被取消，统一走 finally 清理。
        }
        finally
        {
            connection.RequestAbort = null;
            linked.Cancel();
            sessions.Unregister(connection);
            connection.CompleteOutbound();

            var inFlight = connection.InFlightIds();
            if (inFlight.Count > 0)
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
                    await service.ReleaseCommandsAsync(agentId, inFlight, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "释放网关代理 {AgentId} 的断线命令失败。", agentId);
                }
            }
        }

        await pump;
        await commandPump;
    }

    public async Task<RenewCertificateResponse> RenewCertificateAsync(
        RenewCertificateRequest request,
        ServerCallContext context,
        Guid agentId)
    {
        if (!string.IsNullOrWhiteSpace(request.AgentId)
            && (!Guid.TryParse(request.AgentId, out var claimed) || claimed != agentId))
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "agent_id 与证书身份不一致。"));
        }

        using var scope = scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
        var certificates = scope.ServiceProvider.GetRequiredService<GatewayAgentCertificateService>();
        var agent = await service.GetEntityAsync(agentId, context.CancellationToken);
        var renewed = await service.RenewAsync(agent, request.CsrPem, context.CancellationToken);
        var caPem = await certificates.GetCaPemAsync(context.CancellationToken);

        return new RenewCertificateResponse
        {
            CertificatePem = renewed.CertificatePem,
            CaPem = caPem,
            ExpiresAtUnix = renewed.ExpiresAt.ToUnixTimeSeconds(),
        };
    }

    private static SessionAck BuildAck(GatewaySessionOpenResult opened)
    {
        var ack = new SessionAck
        {
            ServerTimeUnix = opened.ServerTime.ToUnixTimeSeconds(),
            SessionId = opened.SessionId,
            ProtocolVersion = opened.ProtocolVersion,
            HeartbeatSeconds = opened.HeartbeatSeconds,
            DesiredConfigRevision = opened.DesiredConfigRevision,
            AgentStatus = opened.AgentStatus,
        };
        ack.Features.AddRange(opened.Features);
        return ack;
    }

    private async Task PumpCommandsAsync(
        Guid agentId,
        GatewaySessionConnection connection,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (connection.IsDraining || connection.IsTerminated)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
                    continue;
                }

                AgentCommandEnvelope? command;
                using (var scope = scopeFactory.CreateScope())
                {
                    var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
                    command = await service.ClaimNextForSessionAsync(
                        agentId,
                        connection.BusyKinds(),
                        cancellationToken);
                }

                if (command is null)
                {
                    await connection.WaitForCommandsAsync(TimeSpan.FromSeconds(2), cancellationToken);
                    continue;
                }

                var slot = GatewayAgentService.SlotForKind(command.Kind);
                if (!connection.TryAddInFlight(command.Id, slot))
                {
                    using var scope = scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
                    await service.ReleaseCommandsAsync(agentId, [command.Id], cancellationToken);
                    continue;
                }

                try
                {
                    await connection.WriteAsync(new ServerMessage
                    {
                        GatewayCommand = new GatewayCommand
                        {
                            CommandId = command.Id.ToString(),
                            Kind = command.Kind,
                            PayloadJson = command.Payload.GetRawText(),
                            DeadlineUnixMs = command.Deadline.ToUnixTimeMilliseconds(),
                            IdempotencyKey = command.Id.ToString(),
                        },
                    }, cancellationToken);
                }
                catch
                {
                    connection.RemoveInFlight(command.Id);
                    throw;
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ChannelClosedException or IOException)
        {
            // 会话结束时正常退出。
        }
    }

    private async Task PumpOutboundAsync(
        GatewaySessionConnection connection,
        IServerStreamWriter<ServerMessage> writer,
        CancellationTokenSource linked)
    {
        try
        {
            await foreach (var message in connection.Outbound.ReadAllAsync(linked.Token))
            {
                await writer.WriteAsync(message, linked.Token);
                if (message.PayloadCase == ServerMessage.PayloadOneofCase.SessionTerminate)
                {
                    connection.TerminateWritten.TrySetResult();
                }
            }
        }
        catch (Exception ex) when (ex is RpcException or OperationCanceledException or IOException)
        {
            // 写端失败时主动取消读取端，避免半开连接。
            linked.Cancel();
        }
        finally
        {
            connection.TerminateWritten.TrySetResult();
        }
    }
}
