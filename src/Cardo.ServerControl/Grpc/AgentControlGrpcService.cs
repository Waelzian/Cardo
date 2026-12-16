using System.Security.Claims;
using Cardo.Agent.V1;
using Cardo.ServerControl.Security;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Grpc;

/// <summary>服务器代理控制通道：遥测、证书续期与 Session 双向流。</summary>
[Authorize(Policy = CardoDefaults.ServerAgentPolicy)]
public sealed partial class AgentControlGrpcService(
    ServerTelemetryService telemetry,
    ServerAgentCertificateService certificates,
    ServerAgentSessionHub hub,
    AgentSessionDispatcher dispatcher,
    ILogger<AgentControlGrpcService> logger)
    : AgentControl.AgentControlBase
{
    public override async Task<TelemetryAck> ReportTelemetry(
        TelemetryBatch request,
        ServerCallContext context)
    {
        var serverId = ResolveServerId(context, request.ServerId);
        var result = await telemetry.ReportAsync(serverId, request, context.CancellationToken);

        return new TelemetryAck
        {
            ServerTimeUnix = result.ServerTime.ToUnixTimeSeconds(),
            ServerTimeUnixMs = result.ServerTime.ToUnixTimeMilliseconds(),
            Status = result.Status,
            AcceptedThroughBatchSeq = result.AcceptedThroughBatchSeq,
            AcceptedThroughSampleSeq = result.AcceptedThroughSampleSeq,
            PolicyRevision = result.PolicyRevision,
            RetryAfterMs = result.RetryAfterMs,
        };
    }

    public override async Task<RenewCertificateResponse> RenewCertificate(
        RenewCertificateRequest request,
        ServerCallContext context)
    {
        var serverId = ResolveServerId(context, request.ServerId);
        var renewed = await certificates.RenewAsync(
            serverId,
            request.CsrPem,
            context.CancellationToken);

        return new RenewCertificateResponse
        {
            CertificatePem = renewed.CertificatePem,
            CaPem = renewed.CaPem,
            ExpiresAtUnix = renewed.ExpiresAt.ToUnixTimeSeconds(),
        };
    }

    public override async Task Session(
        IAsyncStreamReader<AgentMessage> requestStream,
        IServerStreamWriter<ServerMessage> responseStream,
        ServerCallContext context)
    {
        var serverId = ResolveServerId(context, string.Empty);
        var connection = hub.Register(serverId);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        connection.RequestAbort = linked.Cancel;

        var pump = Task.Run(
            () => PumpOutboundAsync(connection, responseStream, linked),
            CancellationToken.None);

        try
        {
            await foreach (var message in requestStream.ReadAllAsync(linked.Token))
            {
                if (!string.IsNullOrWhiteSpace(message.ServerId)
                    && (!Guid.TryParse(message.ServerId, out var claimed) || claimed != serverId))
                {
                    logger.LogWarning("服务器 {ServerId} 的代理消息声明的身份与证书不一致。", serverId);
                    await connection.SendAsync(new ServerMessage
                    {
                        SessionTerminate = new SessionTerminate { Reason = "protocol_error" },
                    }, linked.Token);
                    break;
                }

                if (!connection.IsEstablished
                    && message.PayloadCase != AgentMessage.PayloadOneofCase.Hello)
                {
                    await connection.SendAsync(new ServerMessage
                    {
                        SessionTerminate = new SessionTerminate { Reason = "protocol_error" },
                    }, linked.Token);
                    break;
                }

                try
                {
                    await dispatcher.DispatchAsync(connection, message, linked.Token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "处理服务器 {ServerId} 的代理消息失败。", serverId);
                }

                if (connection.IsTerminationRequested)
                {
                    break;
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
            hub.Unregister(connection);
        }

        await pump;
    }

    private static async Task PumpOutboundAsync(
        AgentConnection connection,
        IServerStreamWriter<ServerMessage> writer,
        CancellationTokenSource linked)
    {
        try
        {
            await foreach (var message in connection.Outbound.ReadAllAsync(linked.Token))
            {
                await writer.WriteAsync(message, linked.Token);
            }
        }
        catch (Exception ex) when (ex is RpcException or OperationCanceledException or IOException)
        {
            // 写端失败时主动取消读取端，避免半开连接。
        }
        finally
        {
            linked.Cancel();
        }
    }

    private static Guid ResolveServerId(ServerCallContext context, string requestServerId)
    {
        var claim = context.GetHttpContext().User.FindFirstValue(CardoDefaults.ServerAgentIdClaim);

        if (!Guid.TryParse(claim, out var authenticated))
        {
            throw new RpcException(
                new Status(StatusCode.Unauthenticated, "服务器代理身份缺失。"));
        }

        if (!string.IsNullOrWhiteSpace(requestServerId)
            && (!Guid.TryParse(requestServerId, out var requested) || requested != authenticated))
        {
            throw new RpcException(
                new Status(StatusCode.PermissionDenied, "server_id 与证书身份不一致。"));
        }

        return authenticated;
    }
}
