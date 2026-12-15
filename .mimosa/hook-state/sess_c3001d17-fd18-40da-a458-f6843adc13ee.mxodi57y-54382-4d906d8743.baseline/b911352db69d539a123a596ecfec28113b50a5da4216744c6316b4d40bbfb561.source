using System.Security.Claims;
using Cardo.Agent.V1;
using Cardo.GatewayControl.Grpc;
using Cardo.ServerControl.Grpc;
using Cardo.Shared;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;

namespace Cardo.Host.AgentProtocol;

/// <summary>
/// 统一 AgentControl gRPC 入口：同一 AgentControl 服务按 mTLS 证书身份与 SessionHello.roles
/// 路由到服务器代理或网关代理处理。跨模块编排放在 Host，避免业务模块互相引用。
/// </summary>
[Authorize(Policy = CardoDefaults.ControlAgentPolicy)]
public sealed class AgentControlGrpcRouter(
    AgentControlGrpcService serverAgent,
    GatewayAgentGrpcEndpoint gatewayAgent)
    : AgentControl.AgentControlBase
{
    public override Task<TelemetryAck> ReportTelemetry(
        TelemetryBatch request,
        ServerCallContext context)
    {
        EnsureServerAgent(context);
        return serverAgent.ReportTelemetry(request, context);
    }

    public override Task<RenewCertificateResponse> RenewCertificate(
        RenewCertificateRequest request,
        ServerCallContext context)
    {
        if (TryGetGatewayAgentId(context, out var agentId))
        {
            return gatewayAgent.RenewCertificateAsync(request, context, agentId);
        }

        EnsureServerAgent(context);
        return serverAgent.RenewCertificate(request, context);
    }

    public override Task Session(
        IAsyncStreamReader<AgentMessage> requestStream,
        IServerStreamWriter<ServerMessage> responseStream,
        ServerCallContext context)
    {
        if (TryGetGatewayAgentId(context, out var agentId))
        {
            return gatewayAgent.SessionAsync(requestStream, responseStream, context, agentId);
        }

        EnsureServerAgent(context);
        return serverAgent.Session(requestStream, responseStream, context);
    }

    public override Task BulkSession(
        IAsyncStreamReader<BulkFrame> requestStream,
        IServerStreamWriter<BulkFrame> responseStream,
        ServerCallContext context)
    {
        EnsureServerAgent(context);
        return serverAgent.BulkSession(requestStream, responseStream, context);
    }

    private static bool TryGetGatewayAgentId(ServerCallContext context, out Guid agentId)
    {
        var claim = context.GetHttpContext().User.FindFirstValue(CardoDefaults.AgentIdClaim);
        return Guid.TryParse(claim, out agentId);
    }

    private static void EnsureServerAgent(ServerCallContext context)
    {
        var claim = context.GetHttpContext().User.FindFirstValue(CardoDefaults.ServerAgentIdClaim);
        if (!Guid.TryParse(claim, out _))
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "该 RPC 仅允许服务器代理调用。"));
        }
    }
}
