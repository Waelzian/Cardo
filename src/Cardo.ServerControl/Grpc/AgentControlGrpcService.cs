using System.Security.Claims;
using Cardo.Agent.V1;
using Cardo.ServerControl.Security;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;

namespace Cardo.ServerControl.Grpc;

/// <summary>服务器代理控制通道：遥测上报与在线证书续期。</summary>
[Authorize(Policy = CardoDefaults.ServerAgentPolicy)]
public sealed class AgentControlGrpcService(
    ServerTelemetryService telemetry,
    ServerAgentCertificateService certificates,
    IClock clock)
    : AgentControl.AgentControlBase
{
    public override async Task<TelemetryAck> ReportTelemetry(
        TelemetryReport request,
        ServerCallContext context)
    {
        var serverId = ResolveServerId(context, request.ServerId);
        await telemetry.ReportAsync(serverId, request, context.CancellationToken);

        return new TelemetryAck
        {
            ServerTimeUnix = clock.UtcNow.ToUnixTimeSeconds(),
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
