using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 消费者凭据：类型是 APISIX 认证插件名，非密文字段存 config，密文字段按 field path 加密存储；
/// 明文只在创建响应出现一次，撤销/过期由 credential_sync 在 60 秒内从数据面移除。
/// </summary>
public sealed class CredentialService(
    CardoDbContext db,
    PluginSchemaStore schemas,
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
        var type = string.IsNullOrWhiteSpace(request.Type)
            ? "key-auth"
            : request.Type.Trim().ToLowerInvariant();

        var schema = await schemas.GetConsumerSchemaAsync(consumer.DeploymentId, type, cancellationToken)
                     ?? throw BusinessErrorException.Invalid(
                         "credential_type_unavailable",
                         $"插件 {type} 没有可用的消费者凭据 schema；请先探测插件目录并确认插件已装载。");

        var now = clock.UtcNow;

        if (request.ExpiresAt is { } expiresAt && expiresAt <= now)
        {
            throw BusinessErrorException.Invalid("invalid_expiry", "凭据过期时间必须晚于当前时间。");
        }

        var config = request.Config is null
            ? new JsonObject()
            : (JsonObject)request.Config.DeepClone();

        // 兼容旧版 API Key 请求：没有 config 时用 Key 字段作为 key-auth.key。
        if (type == "key-auth"
            && string.IsNullOrWhiteSpace(ReadString(config["key"])))
        {
            var key = string.IsNullOrWhiteSpace(request.Key)
                ? GenerateKey()
                : ValidateImportedKey(request.Key);
            config["key"] = key;
        }

        var secretFields = PluginSupport.EncryptFields(type, schema)
            .ToHashSet(StringComparer.Ordinal);

        if (secretFields.Count == 0)
        {
            throw BusinessErrorException.Invalid(
                "credential_type_unsupported",
                $"插件 {type} 的消费者 schema 没有可识别的密钥字段，暂不支持创建凭据。");
        }
        var required = (schema["required"] as JsonArray)?
            .Select(x => x?.GetValue<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .ToList() ?? [];

        foreach (var field in required)
        {
            if (config[field] is null)
            {
                throw BusinessErrorException.Invalid(
                    "credential_field_required",
                    $"凭据字段 {field} 必填。");
            }
        }

        var secrets = new JsonObject();
        var stored = new JsonObject();

        foreach (var pair in config)
        {
            if (!secretFields.Contains(pair.Key))
            {
                stored[pair.Key] = pair.Value?.DeepClone();
                continue;
            }

            var secret = ReadString(pair.Value)
                         ?? throw BusinessErrorException.Invalid(
                             "invalid_credential_field",
                             $"凭据字段 {pair.Key} 必须是字符串。");

            if (string.IsNullOrWhiteSpace(secret))
            {
                throw BusinessErrorException.Invalid(
                    "credential_field_required",
                    $"凭据字段 {pair.Key} 不能为空。");
            }

            secrets[pair.Key] = secret;
        }

        var identityField = AuthPluginPolicy.IdentityFieldFor(type);
        var identity = identityField is null
            ? null
            : ReadString(secrets[identityField]) ?? ReadString(stored[identityField]);

        if (string.IsNullOrWhiteSpace(identity))
        {
            identity = ReadString(secrets.FirstOrDefault().Value);
        }

        if (string.IsNullOrWhiteSpace(identity))
        {
            throw BusinessErrorException.Invalid(
                "credential_identity_missing",
                "凭据缺少可用的身份字段，无法判重。");
        }

        // key-auth 保留旧版哈希格式，迁移后的存量 key 仍能判重；其他类型按 type 隔离。
        var identityHash = type == "key-auth"
            ? GatewaySecretProtector.Hash(identity.Trim())
            : GatewaySecretProtector.Hash($"{type}:{identity.Trim()}");

        if (await db.GatewayConsumerCredentials.AnyAsync(
                x => x.IdentityHash == identityHash,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "duplicate_credential",
                "该凭据身份已被其他消费者使用。");
        }

        var firstSecret = ReadString(secrets.FirstOrDefault().Value);
        var credential = new GatewayConsumerCredential
        {
            Id = Guid.CreateVersion7(),
            ConsumerId = consumerId,
            Type = type,
            Name = GatewayValidation.OptionalText(request.Name, 100, "凭据名称"),
            Identifier = identityField is not null && stored[identityField] is not null
                ? ReadString(stored[identityField])
                : null,
            SecretPrefix = type == "key-auth" && !string.IsNullOrEmpty(firstSecret)
                ? firstSecret[..Math.Min(8, firstSecret.Length)]
                : string.Empty,
            IdentityHash = identityHash,
            Config = stored.ToJsonString(),
            ExpiresAt = request.ExpiresAt?.ToUniversalTime(),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
            Secrets = secrets.Select(pair => new GatewayConsumerCredentialSecret
            {
                CredentialId = Guid.Empty,
                FieldPath = $"plugins.{type}.{pair.Key}",
                Ciphertext = protector.ProtectCredentialKey(pair.Value!.GetValue<string>()),
                UpdatedAt = now,
            }).ToList(),
        };

        foreach (var secret in credential.Secrets)
        {
            secret.CredentialId = credential.Id;
        }

        db.GatewayConsumerCredentials.Add(credential);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict(
                "duplicate_credential",
                "该凭据身份已被其他消费者使用。");
        }

        await WriteAuditAsync(
            "gateway.credential.created",
            credential.Id,
            actor,
            new { consumer_id = consumer.Id, type, prefix = credential.SecretPrefix },
            cancellationToken);

        return new CreateCredentialResponse(ToResponse(db, credential), secrets);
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
            new { consumer_id = credential.ConsumerId, type = credential.Type, prefix = credential.SecretPrefix },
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

    private static string? ReadString(JsonNode? node)
        => node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;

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
            credential.Type,
            credential.Name,
            credential.Identifier,
            credential.SecretPrefix,
            ParseConfig(credential.Config),
            credential.ExpiresAt,
            credential.RevokedAt,
            credential.CreatedAt,
            credential.UpdatedAt,
            RowVersion.Read(db, credential));

    private static JsonObject ParseConfig(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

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
