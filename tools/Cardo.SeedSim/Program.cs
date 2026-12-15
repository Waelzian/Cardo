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

    var (certPem, keyPem, notBefore, notAfter) = SimulatorCertificates.Create(seed);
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
