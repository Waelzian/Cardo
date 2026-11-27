using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 插件包 manifest 的校验、存储与删除保护。Phase 2 只保存元数据（schema/位置/密钥字段/
/// 元数据 schema），不保存或安装 .lua 二进制；安装与签名在 Phase 4。
/// </summary>
public sealed class PluginPackService(
    CardoDbContext db,
    PluginPackReferenceService references,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PluginPackListResponse> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginPacks
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return new PluginPackListResponse(rows.Select(ToResponse).ToList());
    }

    public async Task<PluginPackResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.GatewayPluginPacks
                      .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("插件包");

        return ToResponse(row);
    }

    public async Task<PluginPackResponse> CreateAsync(
        PluginPackUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var values = PluginPackManifest.Validate(request);
        await EnsureNameAvailableAsync(values.Name, null, cancellationToken);
        EnsureNotBuiltin(values.Name);

        var now = clock.UtcNow;
        var row = new GatewayPluginPack
        {
            Id = Guid.CreateVersion7(),
            CreatedAt = now,
            CreatedBy = actor.Id,
            Source = PluginPackSources.Manual,
        };

        PluginPackManifest.Apply(row, values, now);

        try
        {
            db.GatewayPluginPacks.Add(row);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("plugin_pack_conflict", "同名插件包已存在。");
        }

        await WriteAuditAsync("gateway.plugin_pack.created", row, actor, cancellationToken);
        return ToResponse(row);
    }

    public async Task<PluginPackResponse> UpdateAsync(
        Guid id,
        PluginPackUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var row = await db.GatewayPluginPacks.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("插件包");

        var values = PluginPackManifest.Validate(request);

        if (!string.Equals(values.Name, row.Name, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("plugin_pack_name_immutable", "插件包名称创建后不可修改。");
        }

        EnsureNotBuiltin(values.Name);
        RowVersion.Apply(db, row, request.Version);
        PluginPackManifest.Apply(row, values, clock.UtcNow);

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
            throw BusinessErrorException.Conflict("plugin_pack_conflict", "同名插件包已存在。");
        }

        await WriteAuditAsync("gateway.plugin_pack.updated", row, actor, cancellationToken);
        return ToResponse(row);
    }

    public async Task<PluginPackResponse> ImportAsync(
        PluginPackImportRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Manifest))
        {
            throw BusinessErrorException.Invalid("plugin_pack_manifest_required", "请提供 manifest JSON。");
        }

        JsonObject manifest;

        try
        {
            manifest = JsonNode.Parse(request.Manifest) as JsonObject
                       ?? throw BusinessErrorException.Invalid(
                           "plugin_pack_manifest_invalid",
                           "manifest 必须是 JSON 对象。");
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_manifest_invalid",
                "manifest 不是合法 JSON。");
        }

        var upsert = new PluginPackUpsertRequest(
            PluginPackManifest.ReadString(manifest, "name"),
            PluginPackManifest.ReadString(manifest, "displayName") is { Length: > 0 } display ? display : PluginPackManifest.ReadString(manifest, "name"),
            PluginPackManifest.ReadString(manifest, "version"),
            PluginPackManifest.ReadString(manifest, "category"),
            PluginPackManifest.ReadString(manifest, "description"),
            PluginPackManifest.ReadNode(manifest, "schema") ?? "{}",
            PluginPackManifest.ReadNode(manifest, "metadataSchema"),
            PluginPackManifest.ReadNode(manifest, "uiSchema"),
            PluginPackManifest.ReadStrings(manifest, "positions"),
            PluginPackManifest.ReadStrings(manifest, "encryptFields"),
            PluginPackManifest.ReadString(manifest, "apisixVersionRange"),
            PluginPackManifest.ReadString(manifest, "docsUrl"),
            PluginPackStatuses.Active,
            null);

        var values = PluginPackManifest.Validate(upsert);
        EnsureNotBuiltin(values.Name);

        var existing = await db.GatewayPluginPacks
            .FirstOrDefaultAsync(x => x.Name == values.Name, cancellationToken);

        if (existing is not null && !request.Replace)
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_conflict",
                $"插件包 {values.Name} 已存在；如需升级请使用 replace。");
        }

        var now = clock.UtcNow;

        if (existing is null)
        {
            existing = new GatewayPluginPack
            {
                Id = Guid.CreateVersion7(),
                CreatedAt = now,
                CreatedBy = actor.Id,
                Source = PluginPackSources.Manual,
            };
            db.GatewayPluginPacks.Add(existing);
        }
        else if (string.Equals(existing.Version, values.Version, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_version_conflict",
                $"插件包 {values.Name} 的版本 {values.Version} 已存在，请提升版本号。");
        }

        PluginPackManifest.Apply(existing, values, now);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("plugin_pack_conflict", "同名插件包已存在。");
        }

        await WriteAuditAsync(
            existing.CreatedAt == now ? "gateway.plugin_pack.imported" : "gateway.plugin_pack.updated",
            existing,
            actor,
            cancellationToken);

        return ToResponse(existing);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var row = await db.GatewayPluginPacks.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("插件包");

        var usedBy = await references.FindAsync(row.Name, cancellationToken);

        if (usedBy.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_in_use",
                $"插件包 {row.Name} 仍被引用：{string.Join('、', usedBy)}。");
        }

        await db.GatewayPluginOverrides
            .Where(x => x.PluginName == row.Name)
            .ExecuteDeleteAsync(cancellationToken);

        db.GatewayPluginPacks.Remove(row);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.plugin_pack.deleted", row, actor, cancellationToken);
    }


    private async Task EnsureNameAvailableAsync(
        string name,
        Guid? excludeId,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayPluginPacks.AnyAsync(
            x => x.Name == name && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("plugin_pack_conflict", $"插件包 {name} 已存在。");
        }
    }

    private static void EnsureNotBuiltin(string name)
    {
        if (PluginCatalog.Find(name) is not null
            || PluginSupport.IsSystemGenerated(name)
            || PluginSupport.IsRejected(name)
            || PluginSupport.IsUnsafe(name))
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_builtin",
                $"插件 {name} 是内置/系统/拒绝插件，不能作为自定义插件包；请使用部署覆盖调整内置插件。");
        }
    }


    private PluginPackResponse ToResponse(GatewayPluginPack row)
        => new(
            row.Id,
            row.Name,
            row.DisplayName,
            row.Version,
            row.Category,
            row.Description,
            row.Schema,
            row.MetadataSchema,
            row.UiSchema,
            row.Positions,
            row.EncryptFields,
            row.VersionRange,
            row.DocsUrl,
            row.Source,
            row.Status,
            row.CreatedAt,
            row.UpdatedAt,
            RowVersion.Read(db, row));

    private Task WriteAuditAsync(
        string action,
        GatewayPluginPack row,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            row.Id.ToString(),
            JsonSerializer.Serialize(new { name = row.Name, version = row.Version }),
            actor.IpAddress,
            cancellationToken);

}
