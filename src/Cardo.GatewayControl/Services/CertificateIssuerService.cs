using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 平台级 ACME 签发配置。DNS 凭据与 ACME 账户私钥只加密保存，接口永不回显；
/// 读写需要 platform.settings.write + MFA。
/// </summary>
public sealed class CertificateIssuerService(
    CardoDbContext db,
    GatewaySecretProtector protector,
    Security.Dns.DnsProviderResolver dnsProviders,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<CertificateIssuerResponse>> ListAsync(
        CancellationToken cancellationToken)
    {
        var issuers = await db.CertificateIssuers
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var counts = await db.GatewayCertificates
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
        var count = await db.GatewayCertificates.CountAsync(x => x.AcmeIssuerId == id, cancellationToken);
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

        await WriteAuditAsync("gateway.certificate_issuer.created", issuer.Id, actor, cancellationToken);
        return ToResponse(issuer, 0);
    }

    public async Task<CertificateIssuerResponse> UpdateAsync(
        Guid id,
        UpdateCertificateIssuerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var issuer = await FindAsync(id, cancellationToken);
        var values = Validate(request.Issuer, isCreate: false);

        if (await db.CertificateIssuers.AnyAsync(
                x => x.Name == values.Name && x.Id != id,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_issuer", "已存在同名签发配置。");
        }

        if (values.Credentials is null && values.Provider != issuer.Provider)
        {
            throw BusinessErrorException.Invalid(
                "missing_provider_credentials",
                "切换 DNS 提供商时必须重新填写凭据。");
        }

        RowVersion.Apply(db, issuer, request.Version);
        var providerChanged = !string.Equals(values.Provider, issuer.Provider, StringComparison.Ordinal);
        var directoryChanged = !string.Equals(
            values.AcmeDirectory,
            issuer.AcmeDirectory,
            StringComparison.Ordinal);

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

            // 只换 DNS 凭据时不重置 ACME 账户；仅在 provider/目录变化时重新注册。
            if (providerChanged || directoryChanged)
            {
                issuer.AccountKeyCiphertext = null;
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_issuer", "已存在同名签发配置。");
        }

        await WriteAuditAsync("gateway.certificate_issuer.updated", issuer.Id, actor, cancellationToken);
        return ToResponse(issuer, 0);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var issuer = await FindAsync(id, cancellationToken);

        if (await db.GatewayCertificates.AnyAsync(x => x.AcmeIssuerId == id, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "issuer_in_use",
                "签发配置仍被证书引用，请先删除或改绑证书。");
        }

        db.CertificateIssuers.Remove(issuer);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.certificate_issuer.deleted", id, actor, cancellationToken);
    }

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

    /// <summary>改绑前验证域名能在该签发配置的 DNS provider 下解析到 zone；5 秒超时。</summary>
    public async Task EnsureDomainsResolvableAsync(
        CertificateIssuer issuer,
        IReadOnlyList<string> domains,
        CancellationToken cancellationToken)
    {
        if (domains.Count == 0)
        {
            return;
        }

        var credentials = ReadCredentials(issuer);
        var provider = dnsProviders.Resolve(issuer.Provider);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        foreach (var domain in domains)
        {
            try
            {
                await provider.ResolveZoneAsync(credentials, domain, timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw BusinessErrorException.Conflict(
                    "issuer_domain_unresolved",
                    $"签发配置解析 {domain} 超时，未改绑。");
            }
            catch (BusinessErrorException ex)
            {
                throw BusinessErrorException.Conflict(
                    "issuer_domain_unresolved",
                    $"签发配置无法解析 {domain}：{ex.Message}");
            }
            catch (HttpRequestException ex)
            {
                throw BusinessErrorException.Conflict(
                    "issuer_domain_unresolved",
                    $"签发配置解析 {domain} 失败：{ex.Message}");
            }
        }
    }

    private static IssuerValues Validate(CertificateIssuerUpsertRequest request, bool isCreate)
    {
        var name = GatewayValidation.RequiredText(request.Name, 100, "签发配置名称");
        var provider = request.Provider?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!CertificateIssuerProviders.IsValid(provider))
        {
            throw BusinessErrorException.Invalid("invalid_provider", "DNS 提供商只能是 cloudflare 或 aliyun。");
        }

        var directory = request.AcmeDirectory?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!AcmeDirectories.IsValid(directory))
        {
            throw BusinessErrorException.Invalid(
                "invalid_acme_directory",
                "ACME 目录只能是 letsencrypt-staging 或 letsencrypt-production。");
        }

        var email = GatewayValidation.RequiredText(request.AccountEmail, 255, "账户邮箱");

        if (!email.Contains('@', StringComparison.Ordinal) || email.StartsWith('@') || email.EndsWith('@'))
        {
            throw BusinessErrorException.Invalid("invalid_email", "账户邮箱格式不合法。");
        }

        if (request.RenewalLeadDays is < 7 or > 60)
        {
            throw BusinessErrorException.Invalid("invalid_renewal_lead", "续期提前天数需在 7 到 60 天之间。");
        }

        JsonObject? credentials = null;

        if (request.ProviderCredentials is { Count: > 0 } provided)
        {
            credentials = (JsonObject)provided.DeepClone();
            ValidateCredentials(provider, credentials);
        }
        else if (isCreate)
        {
            throw BusinessErrorException.Invalid("missing_provider_credentials", "新建签发配置必须填写 DNS 凭据。");
        }

        return new IssuerValues(
            name,
            provider,
            directory,
            email,
            request.RenewalLeadDays,
            credentials);
    }

    private static void ValidateCredentials(string provider, JsonObject credentials)
    {
        if (provider == CertificateIssuerProviders.Cloudflare)
        {
            if (string.IsNullOrWhiteSpace(credentials["apiToken"]?.GetValue<string>()))
            {
                throw BusinessErrorException.Invalid("invalid_credentials", "Cloudflare 凭据需要 apiToken。");
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(credentials["accessKeyId"]?.GetValue<string>())
            || string.IsNullOrWhiteSpace(credentials["accessKeySecret"]?.GetValue<string>()))
        {
            throw BusinessErrorException.Invalid(
                "invalid_credentials",
                "阿里云凭据需要 accessKeyId 与 accessKeySecret。");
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
            RowVersion.Read(db, issuer));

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

    private sealed record IssuerValues(
        string Name,
        string Provider,
        string AcmeDirectory,
        string AccountEmail,
        int RenewalLeadDays,
        JsonObject? Credentials);
}
