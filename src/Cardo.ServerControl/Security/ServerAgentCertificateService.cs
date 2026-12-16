using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Security;

/// <summary>
/// 服务器代理证书：与网关代理共用面板 CA，SAN 为 <c>cardo:server-agent:{id}</c>。
/// 入网证书 30 天有效；在线续期时旧序列号保留 24 小时过渡。
/// </summary>
public sealed class ServerAgentCertificateService(
    CardoDbContext db,
    AgentCaService ca,
    AgentEndpointCertificate endpoint,
    ServerAgentCertificateValidationCache validationCache,
    IOptions<ServerOptions> options,
    AuditEventWriter audit,
    IClock clock)
{
    private static readonly TimeSpan ValidationCacheTtl = TimeSpan.FromSeconds(30);

    public string PanelUrl => options.Value.PublicUrl;

    public string? ServerCertificateSha256 => endpoint.Sha256;

    public Task<string> GetCaPemAsync(CancellationToken cancellationToken)
        => ca.GetCaPemAsync(cancellationToken);

    public async Task<(string CertificatePem, DateTimeOffset ExpiresAt, string Serial)> SignAsync(
        Guid serverId,
        string csrPem,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ca.SignClientCertificateAsync(
                $"cardo:server-agent:{serverId}",
                csrPem,
                TimeSpan.FromDays(options.Value.CertificateLifetimeDays),
                cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            throw BusinessErrorException.Invalid("server_agent_certificate_invalid", ex.Message);
        }
    }

    public async Task<ServerAgentIdentity?> ValidateIdentityAsync(
        X509Certificate2? certificate,
        CancellationToken cancellationToken)
    {
        if (certificate is null)
        {
            return null;
        }

        var cacheKey = Convert.ToHexString(SHA256.HashData(certificate.RawData));
        if (validationCache.TryGet(cacheKey, out var cached))
        {
            return cached;
        }

        if (!await ca.ValidateChainAsync(certificate, cancellationToken))
        {
            return null;
        }

        var serial = certificate.SerialNumber;
        var now = clock.UtcNow;

        var record = await db.ServerAgentCertificates
            .AsNoTracking()
            .Where(x => x.RevokedAt == null
                        && (x.Serial == serial
                            || (x.PreviousSerial == serial && x.PreviousSerialExpiresAt > now)))
            .OrderByDescending(x => x.IssuedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (record is null || !MatchesSubjectAlternativeName(certificate, record.ServerId))
        {
            return null;
        }

        var server = await db.Servers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == record.ServerId
                     && x.DeletedAt == null
                     && x.Status == ServerStatuses.Active,
                cancellationToken);

        if (server is null)
        {
            return null;
        }

        var identity = new ServerAgentIdentity(server.Id, server.Name);
        validationCache.Set(cacheKey, identity, ValidationCacheTtl);
        return identity;
    }

    public void InvalidateValidationCache(Guid serverId) => validationCache.InvalidateServer(serverId);

    public async Task RevokeActiveForEnrollmentAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await db.ServerAgentCertificates
            .Where(x => x.ServerId == serverId && x.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.RevokedAt, now)
                    .SetProperty(x => x.PreviousSerial, (string?)null)
                    .SetProperty(x => x.PreviousSerialExpiresAt, (DateTimeOffset?)null),
                cancellationToken);
        validationCache.InvalidateServer(serverId);
    }

    public async Task<(string CertificatePem, string CaPem, DateTimeOffset ExpiresAt)> RenewAsync(
        Guid serverId,
        string csrPem,
        CancellationToken cancellationToken)
    {
        var server = await db.Servers
                         .FirstOrDefaultAsync(
                             x => x.Id == serverId
                                  && x.DeletedAt == null
                                  && x.Status == ServerStatuses.Active,
                             cancellationToken)
                     ?? throw BusinessErrorException.NotFound("服务器");

        var signed = await SignAsync(serverId, csrPem, cancellationToken);
        var now = clock.UtcNow;

        var records = await db.ServerAgentCertificates
            .Where(x => x.ServerId == serverId && x.RevokedAt == null)
            .OrderByDescending(x => x.IssuedAt)
            .ToListAsync(cancellationToken);

        var record = records.FirstOrDefault();
        foreach (var extra in records.Skip(1))
        {
            extra.RevokedAt = now;
            extra.PreviousSerial = null;
            extra.PreviousSerialExpiresAt = null;
        }

        if (record is null)
        {
            db.ServerAgentCertificates.Add(new ServerAgentCertificate
            {
                Id = Guid.CreateVersion7(),
                ServerId = serverId,
                Serial = signed.Serial,
                IssuedAt = now,
                ExpiresAt = signed.ExpiresAt,
            });
        }
        else
        {
            record.PreviousSerial = record.Serial;
            record.PreviousSerialExpiresAt = now.Add(AgentCaService.RenewalGracePeriod);
            record.Serial = signed.Serial;
            record.IssuedAt = now;
            record.ExpiresAt = signed.ExpiresAt;
        }

        await db.SaveChangesAsync(cancellationToken);
        validationCache.InvalidateServer(serverId);

        await audit.WriteAsync(
            "server.agent.certificate_renewed",
            null,
            "agent",
            "server",
            server.Id.ToString(),
            JsonSerializer.Serialize(new { serial = signed.Serial }),
            null,
            cancellationToken,
            actorType: "agent");

        return (signed.CertificatePem, await GetCaPemAsync(cancellationToken), signed.ExpiresAt);
    }

    private static bool MatchesSubjectAlternativeName(X509Certificate2 certificate, Guid serverId)
    {
        var expected = $"cardo:server-agent:{serverId}";
        var actual = certificate.GetNameInfo(X509NameType.UrlName, false);

        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    public async Task RevokeAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await db.ServerAgentCertificates
            .Where(x => x.ServerId == serverId && x.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.RevokedAt, now)
                    .SetProperty(x => x.PreviousSerial, (string?)null)
                    .SetProperty(x => x.PreviousSerialExpiresAt, (DateTimeOffset?)null),
                cancellationToken);
        validationCache.InvalidateServer(serverId);
    }
}
