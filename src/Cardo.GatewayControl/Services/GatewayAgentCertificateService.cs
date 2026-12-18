using System.Security.Cryptography.X509Certificates;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Platform.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 网关代理证书业务入口。CA 维护与签发已下沉到 <see cref="AgentCaService"/>，
/// 本服务保留原有对外行为，SAN 固定为 <c>cardo:agent:{id}</c>。
/// </summary>
public sealed class GatewayAgentCertificateService(
    CardoDbContext db,
    AgentCaService ca,
    AgentEndpointCertificate endpoint,
    IOptions<GatewayAgentOptions> options,
    IClock clock)
{
    private static readonly TimeSpan CertificateLifetime = TimeSpan.FromDays(90);

    public Task<GatewayAgentCa> EnsureCaAsync(CancellationToken cancellationToken)
        => ca.EnsureCaAsync(cancellationToken);

    public async Task<(string CertificatePem, DateTimeOffset ExpiresAt, string Serial)> SignAsync(
        Guid agentId,
        string csrPem,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ca.SignClientCertificateAsync(
                $"cardo:agent:{agentId}",
                csrPem,
                CertificateLifetime,
                cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            throw BusinessErrorException.Invalid("agent_certificate_invalid", ex.Message);
        }
    }

    public async Task<GatewayAgent?> ValidateAsync(
        X509Certificate2? certificate,
        CancellationToken cancellationToken)
    {
        if (!await ca.ValidateChainAsync(certificate, cancellationToken))
        {
            return null;
        }

        var serial = certificate!.SerialNumber;
        var now = clock.UtcNow;

        var agent = await db.GatewayAgents.FirstOrDefaultAsync(
            x => x.Status != GatewayAgentStatuses.Revoked
                 && (x.CertificateSerial == serial
                     || (x.PreviousCertificateSerial == serial
                         && x.PreviousCertificateExpiresAt > now)),
            cancellationToken);

        if (agent is null)
        {
            return null;
        }

        if (!await db.GatewayDeployments.AnyAsync(
                x => x.Id == agent.DeploymentId && x.DeletedAt == null,
                cancellationToken))
        {
            return null;
        }

        var expected = $"cardo:agent:{agent.Id}";
        var actual = certificate!.GetNameInfo(X509NameType.UrlName, false);
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)
            ? agent
            : null;
    }

    public Task<string> GetCaPemAsync(CancellationToken cancellationToken)
        => ca.GetCaPemAsync(cancellationToken);

    public AgentEnrollmentInfoResponse GetEnrollmentInfo()
        => new(
            options.Value.PublicUrl,
            endpoint.Sha256,
            endpoint.Pem);

    public static string GenerateToken() => AgentCaService.GenerateToken();

    public static string HashToken(string token) => AgentCaService.HashToken(token);

    public static TimeSpan RenewalGracePeriod => AgentCaService.RenewalGracePeriod;
}
