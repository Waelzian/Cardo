using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Certificates.Contracts;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Security;
using Cardo.Certificates.Security.Dns;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Certificates.Services;

/// <summary>
/// 平台级 ACME 签发配置。DNS 凭据与 ACME 账户私钥只加密保存，接口永不回显；
/// 读写需要 platform.settings.write + MFA。
/// </summary>
public sealed partial class CertificateIssuerService
{
    private readonly CardoDbContext db;
    private readonly CertificateSecretProtector protector;
    private readonly DnsProviderResolver dnsProviders;
    private readonly AuditEventWriter audit;
    private readonly IClock clock;

    public CertificateIssuerService(
        CardoDbContext db,
        CertificateSecretProtector protector,
        DnsProviderResolver dnsProviders,
        AuditEventWriter audit,
        IClock clock)
    {
        this.db = db;
        this.protector = protector;
        this.dnsProviders = dnsProviders;
        this.audit = audit;
        this.clock = clock;
    }

    public async Task<IReadOnlyList<CertificateIssuerResponse>> ListAsync(
        CancellationToken cancellationToken)
    {
        var issuers = await db.CertificateIssuers
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var counts = await db.Certificates
            .Where(x => x.AcmeIssuerId != null)
            .GroupBy(x => x.AcmeIssuerId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        return issuers.Select(x => ToResponse(x, counts.GetValueOrDefault(x.Id))).ToList();
    }

    public async Task<CertificateIssuerResponse> GetAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var issuer = await FindAsync(id, cancellationToken);
        var count = await db.Certificates.CountAsync(x => x.AcmeIssuerId == id, cancellationToken);
        return ToResponse(issuer, count);
    }

    public async Task<CertificateIssuerResponse> CreateAsync(
        CertificateIssuerUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var values = Validate(request, isCreate: true);

        if (await db.CertificateIssuers.AnyAsync(x => x.Name == values.Name, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_issuer", "已存在同名签发配置。");
        }

        var now = clock.UtcNow;
        var issuer = new CertificateIssuer
        {
            Id = Guid.CreateVersion7(),
            Name = values.Name,
            Provider = values.Provider,
            AcmeDirectory = values.AcmeDirectory,
            AccountEmail = values.AccountEmail,
            RenewalLeadDays = values.RenewalLeadDays,
            Enabled = request.Enabled,
            ProviderCredentialsCiphertext = protector.ProtectIssuerSecret(
                (values.Credentials ?? throw BusinessErrorException.Invalid(
                    "missing_provider_credentials",
                    "新建签发配置必须填写 DNS 凭据。")).ToJsonString()),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        db.CertificateIssuers.Add(issuer);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_issuer", "已存在同名签发配置。");
        }

        await WriteAuditAsync("certificate_issuer.created", issuer.Id, actor, cancellationToken);
        return ToResponse(issuer, 0);
    }

    public async Task<CertificateIssuerResponse> UpdateAsync(
        Guid id,
        UpdateCertificateIssuerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockConfigurationAsync(cancellationToken);

        var issuer = await FindAsync(id, cancellationToken);
        var values = Validate(request.Issuer, isCreate: false);

        if (await db.CertificateIssuers.AnyAsync(
                x => x.Name == values.Name && x.Id != id,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_issuer", "已存在同名签发配置。");
        }

        if (values.Credentials is null
            && values.Provider != issuer.Provider
            && values.Provider != CertificateIssuerProviders.Http01)
        {
            throw BusinessErrorException.Invalid(
                "missing_provider_credentials",
                "切换 DNS 提供商时必须重新填写凭据。");
        }

        CertificateRowVersion.Apply(db, issuer, request.Version);
        var providerChanged = !string.Equals(values.Provider, issuer.Provider, StringComparison.Ordinal);
        var directoryChanged = !string.Equals(
            values.AcmeDirectory,
            issuer.AcmeDirectory,
            StringComparison.Ordinal);
        var credentialsChanged = values.Credentials is not null;

        if (providerChanged || directoryChanged || credentialsChanged)
        {
            var issuerCertificateIds = db.Certificates
                .Where(x => x.AcmeIssuerId == id)
                .Select(x => x.Id);

            if (await db.CertificateOrders.AnyAsync(
                    x => issuerCertificateIds.Contains(x.CertificateId)
                         && (x.Status == CertificateOrderStatuses.Pending
                             || x.Status == CertificateOrderStatuses.Ready
                             || x.Status == CertificateOrderStatuses.Processing
                             || x.Status == CertificateOrderStatuses.Valid),
                    cancellationToken))
            {
                throw BusinessErrorException.Conflict(
                    "issuer_order_in_progress",
                    "该签发配置存在进行中的 ACME 订单，暂不能修改 DNS 提供商、ACME 目录或凭据。");
            }

            if (await db.CertificateOrders.AnyAsync(
                    x => issuerCertificateIds.Contains(x.CertificateId)
                         && x.DnsRecords != "[]",
                    cancellationToken))
            {
                throw BusinessErrorException.Conflict(
                    "issuer_cleanup_pending",
                    "该签发配置关联的 ACME 订单仍有待清理的 DNS TXT 记录，请等待清理完成后再修改提供商、目录或凭据。");
            }
        }

        issuer.Name = values.Name;
        issuer.Provider = values.Provider;
        issuer.AcmeDirectory = values.AcmeDirectory;
        issuer.AccountEmail = values.AccountEmail;
        issuer.RenewalLeadDays = values.RenewalLeadDays;
        issuer.Enabled = request.Issuer.Enabled;
        issuer.UpdatedAt = clock.UtcNow;

        if (values.Credentials is not null)
        {
            issuer.ProviderCredentialsCiphertext = protector.ProtectIssuerSecret(
                values.Credentials.ToJsonString());
        }
        else if (providerChanged && values.Provider == CertificateIssuerProviders.Http01)
        {
            issuer.ProviderCredentialsCiphertext = protector.ProtectIssuerSecret("{}");
        }

        // provider/目录变化后 ACME 账户必须重新注册；只换 DNS 凭据时保留账户。
        if (providerChanged || directoryChanged)
        {
            issuer.AccountKeyCiphertext = null;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw CertificateRowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_issuer", "已存在同名签发配置。");
        }

        await WriteAuditAsync("certificate_issuer.updated", issuer.Id, actor, cancellationToken);
        var certificateCount = await db.Certificates.CountAsync(x => x.AcmeIssuerId == issuer.Id, cancellationToken);
        return ToResponse(issuer, certificateCount);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockConfigurationAsync(cancellationToken);

        var issuer = await FindAsync(id, cancellationToken);

        if (await db.Certificates.AnyAsync(x => x.AcmeIssuerId == id, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "issuer_in_use",
                "签发配置仍被证书引用，请先删除或改绑证书。");
        }

        db.CertificateIssuers.Remove(issuer);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await WriteAuditAsync("certificate_issuer.deleted", id, actor, cancellationToken);
    }

    private Task LockConfigurationAsync(CancellationToken cancellationToken)
        => db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.Configuration],
            cancellationToken);

    internal async Task<CertificateIssuer> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.CertificateIssuers
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("证书签发配置");

    internal JsonObject ReadCredentials(CertificateIssuer issuer)
    {
        try
        {
            return JsonNode.Parse(
                       protector.UnprotectIssuerSecret(issuer.ProviderCredentialsCiphertext))
                       as JsonObject
                   ?? [];
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException
                                       or JsonException)
        {
            throw BusinessErrorException.Conflict("issuer_credentials_unreadable", "签发配置凭据无法解密。");
        }
    }

    private CertificateIssuerResponse ToResponse(CertificateIssuer issuer, int certificateCount)
        => new(
            issuer.Id,
            issuer.Name,
            issuer.Provider,
            issuer.AcmeDirectory,
            issuer.AccountEmail,
            issuer.RenewalLeadDays,
            issuer.Enabled,
            !string.IsNullOrWhiteSpace(issuer.ProviderCredentialsCiphertext),
            certificateCount,
            issuer.CreatedAt,
            issuer.UpdatedAt,
            CertificateRowVersion.Read(db, issuer));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "certificate_issuer",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
