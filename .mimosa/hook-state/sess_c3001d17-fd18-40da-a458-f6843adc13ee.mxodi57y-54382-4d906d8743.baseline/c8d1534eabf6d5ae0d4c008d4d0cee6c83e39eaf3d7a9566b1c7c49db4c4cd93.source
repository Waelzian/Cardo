using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>插件包 Ed25519 公钥注册表；私钥不进入面板。</summary>
public sealed class PluginSigningKeyService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PluginSigningKeyListResponse> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginSigningKeys
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return new PluginSigningKeyListResponse(rows.Select(ToResponse).ToList());
    }

    public async Task<PluginSigningKeyResponse> CreateAsync(
        PluginSigningKeyCreateRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var keyId = (request.KeyId ?? string.Empty).Trim();
        var name = (request.Name ?? string.Empty).Trim();
        var publicKey = (request.PublicKey ?? string.Empty).Trim();

        if (keyId.Length is 0 or > 100 || name.Length is 0 or > 100)
        {
            throw BusinessErrorException.Invalid("plugin_signing_key_invalid", "keyId 与名称不能为空且最长 100 个字符。");
        }

        if (!PluginPackSigning.IsValidPublicKey(publicKey))
        {
            throw BusinessErrorException.Invalid(
                "plugin_signing_key_invalid",
                "公钥必须是 base64 编码的 32 字节 Ed25519 公钥。");
        }

        if (await db.GatewayPluginSigningKeys.AnyAsync(x => x.KeyId == keyId, cancellationToken))
        {
            throw BusinessErrorException.Conflict("plugin_signing_key_exists", $"公钥 {keyId} 已存在。");
        }

        var row = new GatewayPluginSigningKey
        {
            Id = Guid.CreateVersion7(),
            KeyId = keyId,
            Name = name,
            Algorithm = "ed25519",
            PublicKey = publicKey,
            Enabled = true,
            CreatedBy = actor.Id,
            CreatedAt = clock.UtcNow,
        };

        db.GatewayPluginSigningKeys.Add(row);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_signing_key.created",
            actor.Id,
            actor.Name,
            "gateway_plugin_signing_key",
            row.Id.ToString(),
            JsonSerializer.Serialize(new { keyId = row.KeyId, name = row.Name }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(row);
    }

    public async Task DisableAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var row = await db.GatewayPluginSigningKeys.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("插件包签名公钥");

        if (!row.Enabled)
        {
            return;
        }

        row.Enabled = false;
        row.DisabledAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_signing_key.disabled",
            actor.Id,
            actor.Name,
            "gateway_plugin_signing_key",
            row.Id.ToString(),
            JsonSerializer.Serialize(new { keyId = row.KeyId, name = row.Name }),
            actor.IpAddress,
            cancellationToken);
    }

    private static PluginSigningKeyResponse ToResponse(GatewayPluginSigningKey row)
        => new(
            row.Id,
            row.KeyId,
            row.Name,
            row.Algorithm,
            row.PublicKey,
            row.Enabled,
            row.CreatedAt,
            row.DisabledAt);
}
