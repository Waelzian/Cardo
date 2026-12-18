using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAgentService
{
    public async Task<AgentCertificateResponse> RenewAsync(
        GatewayAgent agent,
        string csrPem,
        CancellationToken cancellationToken)
    {
        if (!await db.GatewayDeployments.AnyAsync(
                x => x.Id == agent.DeploymentId && x.DeletedAt == null,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("agent_revoked", "网关部署已下线，不能续期代理证书。");
        }

        var signed = await certificates.SignAsync(agent.Id, csrPem, cancellationToken);
        var now = clock.UtcNow;

        agent.PreviousCertificateSerial = agent.CertificateSerial;
        agent.PreviousCertificateExpiresAt = now.Add(GatewayAgentCertificateService.RenewalGracePeriod);
        agent.CertificateSerial = signed.Serial;
        agent.CertificateExpiresAt = signed.ExpiresAt;
        agent.ReenrollRequiredAt = null;
        agent.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_agent.certificate_renewed",
            null,
            "agent",
            "gateway_agent",
            agent.Id.ToString(),
            JsonSerializer.Serialize(new { name = agent.Name }),
            null,
            cancellationToken);

        return new AgentCertificateResponse(signed.CertificatePem, signed.ExpiresAt);
    }
}
