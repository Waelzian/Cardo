using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Certificates.Models;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.Platform.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

var options = SeedOptions.Parse(args);

var dbOptions = new DbContextOptionsBuilder<CardoDbContext>()
    .UseNpgsql(options.ConnectionString)
    .UseSnakeCaseNamingConvention()
    .Options;

await using var db = new CardoDbContext(dbOptions);

var keysDirectory = new DirectoryInfo(options.KeysPath);
if (!keysDirectory.Exists)
{
    throw new DirectoryNotFoundException($"Data Protection 密钥目录不存在：{keysDirectory.FullName}");
}

var services = new ServiceCollection();
// 与 Host 使用同一密钥环与证书，否则无法解密/写入受保护的网关密钥。
services.AddCardoDataProtection(new DataProtectionSettings(
    options.KeysPath,
    Environment.GetEnvironmentVariable("DataProtection__CertificatePath"),
    Environment.GetEnvironmentVariable("DataProtection__CertificatePassword"),
    RequireCertificate: false));
await using var provider = services.BuildServiceProvider();
var protector = new GatewaySecretProtector(provider.GetRequiredService<IDataProtectionProvider>());

var deployment = await db.GatewayDeployments
    .SingleOrDefaultAsync(x => x.Name == options.DeploymentName)
    ?? throw new InvalidOperationException($"找不到部署：{options.DeploymentName}");

// 用户归 IdP 库；SeedSim 只连控制面库，系统种子不写具体操作者。
Guid? actor = null;

var now = DateTimeOffset.UtcNow;
var changed = 0;

foreach (var seed in CredentialSeeds.For(options.Stage))
{
    var consumer = await db.GatewayConsumers
        .SingleOrDefaultAsync(x => x.DeploymentId == deployment.Id && x.Username == seed.Username);

    if (consumer is null)
    {
        Console.WriteLine($"跳过 {seed.Username}：部署内没有该调用方。");
        continue;
    }

    var exists = await db.GatewayConsumerCredentials
        .AnyAsync(x => x.ConsumerId == consumer.Id && x.Name == seed.Name);

    if (exists)
    {
        continue;
    }

    db.GatewayConsumerCredentials.Add(new GatewayConsumerCredential
    {
        Id = Guid.CreateVersion7(),
        ConsumerId = consumer.Id,
        Type = "key-auth",
        Name = seed.Name,
        SecretPrefix = seed.Key[..8],
        IdentityHash = GatewaySecretProtector.Hash(seed.Key),
        Config = "{}",
        ExpiresAt = seed.Expired ? now.AddDays(-1) : now.AddDays(seed.ValidDays),
        RevokedAt = seed.Revoked ? now.AddDays(-1) : null,
        CreatedAt = now,
        UpdatedAt = now,
        CreatedBy = actor,
        Secrets =
        [
            new GatewayConsumerCredentialSecret
            {
                FieldPath = "key",
                Ciphertext = protector.ProtectCredentialKey(seed.Key),
                UpdatedAt = now,
            },
        ],
    });
    changed++;
    Console.WriteLine($"已写入 API 密钥：{deployment.Name} / {consumer.DisplayName} / {seed.Name}");
}

foreach (var seed in CertificateSeeds.For(options.Stage))
{
    var exists = await db.GatewayCertificateBindings
        .AnyAsync(x => x.DeploymentId == deployment.Id && x.Name == seed.Name);

    if (exists)
    {
        continue;
    }

    var (certPem, keyPem, notBefore, notAfter) = CreateCertificate(seed);
    var fingerprint = GatewaySecretProtector.Fingerprint(keyPem);
    var material = new CertificateMaterial(
        certPem,
        protector.ProtectCertificateKey(keyPem),
        fingerprint);
    var certificateId = Guid.CreateVersion7();

    db.Certificates.Add(new Certificate
    {
        Id = certificateId,
        Name = $"{deployment.Name} / {seed.Name}",
        Source = CertificateSources.Manual,
        Pairs = CertificateMaterialJson.Serialize([material]),
        MaterialVersion = 1,
        Status = CertificateStatuses.Issued,
        NotBefore = notBefore,
        ExpiresAt = notAfter,
        LastIssuedAt = now,
        CreatedAt = now,
        UpdatedAt = now,
        CreatedBy = actor,
    });

    db.GatewayCertificateBindings.Add(new GatewayCertificateBinding
    {
        Id = Guid.CreateVersion7(),
        DeploymentId = deployment.Id,
        CertificateId = certificateId,
        Name = seed.Name,
        Usage = seed.Usage,
        Snis = [.. seed.Snis],
        SslProtocols = [],
        ClientDepth = 1,
        MaterialVersion = 1,
        AppliedMaterialVersion = 0,
        Status = CertificateBindingStatuses.Pending,
        CreatedAt = now,
        UpdatedAt = now,
        CreatedBy = actor,
    });

    changed++;
    Console.WriteLine($"已写入证书：{deployment.Name} / {seed.Name}（{string.Join(", ", seed.Snis.DefaultIfEmpty("客户端证书"))}）");
}

foreach (var seed in MetadataSeeds.All)
{
    var body = JsonNode.Parse(seed.Body)
        ?? throw new InvalidOperationException($"插件元数据不是合法 JSON：{seed.Plugin}");
    var hash = ResourceNormalizer.Hash(body);

    var existing = await db.GatewayPluginMetadata
        .SingleOrDefaultAsync(x => x.DeploymentId == deployment.Id && x.PluginName == seed.Plugin);

    if (existing is not null)
    {
        existing.Body = body.ToJsonString();
        existing.Hash = hash;
        existing.UpdatedAt = now;
        existing.UpdatedBy = actor;
        Console.WriteLine($"已更新插件元数据：{deployment.Name} / {seed.Plugin}");
    }
    else
    {
        db.GatewayPluginMetadata.Add(new GatewayPluginMetadata
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            PluginName = seed.Plugin,
            Body = body.ToJsonString(),
            Hash = hash,
            CreatedAt = now,
            CreatedBy = actor,
            UpdatedAt = now,
            UpdatedBy = actor,
        });
        Console.WriteLine($"已写入插件元数据：{deployment.Name} / {seed.Plugin}");
    }

    changed++;
}

await db.SaveChangesAsync();

Console.WriteLine($"完成：部署 {deployment.Name}，新增或更新 {changed} 项。");

static (string CertPem, string KeyPem, DateTimeOffset NotBefore, DateTimeOffset NotAfter) CreateCertificate(
    CertificateSeed seed)
{
    using var rsa = RSA.Create(2048);
    var subject = new X500DistinguishedName($"CN={seed.CommonName}");
    var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
    request.CertificateExtensions.Add(new X509KeyUsageExtension(
        X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
        critical: false));

    var usageOid = seed.Usage == CertificateUsages.Client
        ? "1.3.6.1.5.5.7.3.2"
        : "1.3.6.1.5.5.7.3.1";
    request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
        new OidCollection { new(usageOid) },
        critical: false));

    if (seed.Snis.Count > 0)
    {
        var alternatives = new SubjectAlternativeNameBuilder();
        foreach (var sni in seed.Snis)
        {
            alternatives.AddDnsName(sni);
        }

        request.CertificateExtensions.Add(alternatives.Build());
    }

    var notBefore = DateTimeOffset.UtcNow.AddDays(-1);
    var notAfter = DateTimeOffset.UtcNow.AddDays(seed.ValidDays);
    using var certificate = request.CreateSelfSigned(notBefore, notAfter);

    return (
        certificate.ExportCertificatePem(),
        rsa.ExportPkcs8PrivateKeyPem(),
        notBefore,
        notAfter);
}

internal sealed record CredentialSeed(
    string Username,
    string Name,
    string Key,
    int ValidDays,
    bool Expired = false,
    bool Revoked = false);

internal sealed record CertificateSeed(
    string Name,
    string CommonName,
    string Usage,
    List<string> Snis,
    int ValidDays);

internal sealed record MetadataSeed(string Plugin, string Body);

internal sealed record SeedOptions(
    string DeploymentName,
    string ConnectionString,
    string KeysPath,
    string Stage)
{
    public static SeedOptions Parse(string[] args)
    {
        var deployment = "开发网关";
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Port=5432;Database=cardo;Username=cardo";
        var keys = Path.GetFullPath(Path.Combine("deploy", "secrets", "keys"));
        var stage = "dev";

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--deployment" when i + 1 < args.Length:
                    deployment = args[++i];
                    break;
                case "--connection" when i + 1 < args.Length:
                    connection = args[++i];
                    break;
                case "--keys" when i + 1 < args.Length:
                    keys = Path.GetFullPath(args[++i]);
                    break;
                case "--stage" when i + 1 < args.Length:
                    stage = args[++i];
                    break;
                default:
                    throw new ArgumentException($"未知参数：{args[i]}");
            }
        }

        return new SeedOptions(deployment, connection, keys, stage);
    }
}

internal static class CredentialSeeds
{
    public static CredentialSeed[] For(string stage)
    {
        var prefix = stage == "staging" ? "cardo_stg" : "cardo_dev";

        return
        [
            new("partner_orders", "订单系统生产密钥", $"{prefix}_orders_2026_9f3a7c1e", 180),
            new("partner_reports", "报表系统生产密钥", $"{prefix}_reports_2026_4b8d2f6a", 180),
            new("internal_batch", "批处理任务密钥", $"{prefix}_batch_2026_7c1e5a9d", 90),
            new("partner_reports", "报表系统过期密钥", $"{prefix}_reports_expired_2026", 1, Expired: true),
            new("internal_batch", "批处理已撤销密钥", $"{prefix}_batch_revoked_2026", 90, Revoked: true),
        ];
    }
}

internal static class CertificateSeeds
{
    public static CertificateSeed[] For(string stage)
    {
        var serverSni = stage == "staging" ? "staging.cardo.local" : "dev.cardo.local";
        var apiSni = stage == "staging" ? "api.staging.cardo.local" : "api.cardo.local";
        var expiringSni = stage == "staging" ? "expiring.staging.cardo.local" : "expiring.cardo.local";

        return
        [
            new("域名证书", serverSni, CertificateUsages.Server, [serverSni, apiSni], 90),
            new("即将过期证书", expiringSni, CertificateUsages.Server, [expiringSni], 10),
            new("上游客户端证书", "cardo-upstream-client", CertificateUsages.Client, [], 180),
        ];
    }
}

internal static class MetadataSeeds
{
    public static readonly MetadataSeed[] All =
    [
        new("limit-count", """
            {
              "limit_header": "X-RateLimit-Limit",
              "remaining_header": "X-RateLimit-Remaining",
              "reset_header": "X-RateLimit-Reset"
            }
            """),
        new("cors", """
            {
              "allow_origins": {
                "demo": "https://demo.cardo.local",
                "admin": "https://admin.cardo.local"
              }
            }
            """),
        new("oas-validator", """
            {
              "spec_url_ttl": 1800
            }
            """),
    ];
}
