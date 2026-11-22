using System.Security.Cryptography;
using System.Text;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 消费者 API Key。key 由系统生成或导入（至少 32 字符），加密存储、只显示前缀，
/// 明文只在创建响应出现一次；撤销后由 credential_sync 系统发布在 60 秒内移除。
/// </summary>
public sealed class CredentialService(
    CardoDbContext db,
    GatewaySecretProtector protector,
    Background.CredentialSyncService credentialSync,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<ConsumerCredentialResponse>> ListAsync(
        Guid consumerId,
        CancellationToken cancellationToken)
    {
        await EnsureConsumerAsync(consumerId, cancellationToken);

        return (await db.GatewayConsumerCredentials
                .Where(x => x.ConsumerId == consumerId)
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync(cancellationToken))
            .Select(x => ToResponse(db, x))
            .ToList();
    }

    public async Task<CreateCredentialResponse> CreateAsync(
        Guid consumerId,
        CreateCredentialRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var consumer = await EnsureConsumerAsync(consumerId, cancellationToken);
        var key = string.IsNullOrWhiteSpace(request.Key) ? GenerateKey() : ValidateImportedKey(request.Key);
        var now = clock.UtcNow;

        if (request.ExpiresAt is { } expiresAt && expiresAt <= now)
        {
            throw BusinessErrorException.Invalid("invalid_expiry", "凭据过期时间必须晚于当前时间。");
        }

        var hash = GatewaySecretProtector.Hash(key);

        if (await db.GatewayConsumerCredentials.AnyAsync(x => x.KeyHash == hash, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_key", "该 API Key 已被其他消费者使用。");
        }

        var credential = new GatewayConsumerCredential
        {
            Id = Guid.CreateVersion7(),
            ConsumerId = consumerId,
            Name = GatewayValidation.OptionalText(request.Name, 100, "凭据名称"),
            KeyCiphertext = protector.ProtectCredentialKey(key),
            KeyPrefix = key[..Math.Min(8, key.Length)],
            KeyHash = hash,
            ExpiresAt = request.ExpiresAt?.ToUniversalTime(),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        db.GatewayConsumerCredentials.Add(credential);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_key", "该 API Key 已被其他消费者使用。");
        }

        await WriteAuditAsync(
            "gateway.credential.created",
            credential.Id,
            actor,
            new { consumer_id = consumer.Id, prefix = credential.KeyPrefix },
            cancellationToken);

        return new CreateCredentialResponse(ToResponse(db, credential), key);
    }

    public async Task<ConsumerCredentialResponse> RevokeAsync(
        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var credential = await db.GatewayConsumerCredentials
                             .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("凭据");

        if (credential.RevokedAt is not null)
        {
            return ToResponse(db, credential);
        }

        credential.RevokedAt = clock.UtcNow;
        credential.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await WriteAuditAsync(
            "gateway.credential.revoked",
            credential.Id,
            actor,
            new { consumer_id = credential.ConsumerId, prefix = credential.KeyPrefix },
            cancellationToken);

        var deploymentId = await db.GatewayConsumers
            .Where(x => x.Id == credential.ConsumerId)
            .Select(x => x.DeploymentId)
            .FirstAsync(cancellationToken);
        credentialSync.Notify(deploymentId);

        return ToResponse(db, credential);
    }

    private async Task<GatewayConsumer> EnsureConsumerAsync(
        Guid consumerId,
        CancellationToken cancellationToken)
        => await db.GatewayConsumers
               .FirstOrDefaultAsync(x => x.Id == consumerId, cancellationToken)
           ?? throw BusinessErrorException.NotFound("消费者");

    private static string GenerateKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string ValidateImportedKey(string value)
    {
        var key = value.Trim();

        if (key.Length < 32 || key.Length > 256 || key.Any(char.IsWhiteSpace))
        {
            throw BusinessErrorException.Invalid(
                "invalid_key",
                "导入的 API Key 长度需在 32 到 256 个字符之间，且不含空白。");
        }

        return key;
    }

    private static ConsumerCredentialResponse ToResponse(
        CardoDbContext db,
        GatewayConsumerCredential credential)
        => new(
            credential.Id,
            credential.ConsumerId,
            credential.Name,
            credential.KeyPrefix,
            credential.ExpiresAt,
            credential.RevokedAt,
            credential.CreatedAt,
            credential.UpdatedAt,
            RowVersion.Read(db, credential));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        object detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_credential",
            targetId.ToString(),
            System.Text.Json.JsonSerializer.Serialize(detail),
            actor.IpAddress,
            cancellationToken);
}
