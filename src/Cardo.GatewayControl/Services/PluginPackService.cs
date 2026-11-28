using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 插件包逻辑条目与 manifest-only 版本的校验、存储与删除保护。
/// 二进制版本、签名与审批在 <see cref="PluginPackVersionService"/>。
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
            .Where(x => x.DeletedAt == null)
            .Include(x => x.CurrentVersion)
            .Include(x => x.Versions)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return new PluginPackListResponse(rows.Select(ToResponse).ToList());
    }

    public async Task<PluginPackResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.GatewayPluginPacks
                      .Include(x => x.CurrentVersion)
                      .Include(x => x.Versions)
                      .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("插件包");

        return ToResponse(row);
    }

    public async Task<PluginPackResponse> CreateAsync(
        PluginPackUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var values = PluginPackManifest.Validate(request);
        await EnsureNameAvailableAsync(values.Name, cancellationToken);
        EnsureNotBuiltin(values.Name);

        var now = clock.UtcNow;
        var pack = new GatewayPluginPack
        {
            Id = Guid.CreateVersion7(),
            Name = values.Name,
            DisplayName = values.DisplayName,
            Category = values.Category,
            Description = values.Description,
            DocsUrl = values.DocsUrl,
            Source = PluginPackSources.Manual,
            Status = values.Status,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        var version = NewManifestVersion(pack, values, actor, now);
        pack.Versions.Add(version);
        pack.CurrentVersion = version;
        pack.CurrentVersionId = version.Id;

        db.GatewayPluginPacks.Add(pack);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("plugin_pack_conflict", "同名插件包已存在。");
        }

        await WriteAuditAsync("gateway.plugin_pack.created", pack, version, actor, cancellationToken);
        return ToResponse(pack);
    }

    public async Task<PluginPackResponse> UpdateAsync(
        Guid id,
        PluginPackUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var pack = await db.GatewayPluginPacks
                       .Include(x => x.CurrentVersion)
                       .Include(x => x.Versions)
                       .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("插件包");

        var values = PluginPackManifest.Validate(request);

        if (!string.Equals(values.Name, pack.Name, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("plugin_pack_name_immutable", "插件包名称创建后不可修改。");
        }

        if (pack.Versions.Any(x => x.ArchiveCiphertext is { Length: > 0 }))
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_versioned",
                "该插件包已有二进制版本，不能直接改 manifest；请上传新版本。");
        }

        EnsureNotBuiltin(values.Name);
        RowVersion.Apply(db, pack, request.Version);

        var current = pack.CurrentVersion
                      ?? pack.Versions.OrderByDescending(x => x.UploadedAt).FirstOrDefault()
                      ?? throw BusinessErrorException.Conflict("plugin_pack_version_missing", "插件包没有可更新版本。");

        var now = clock.UtcNow;
        current.Version = values.Version;
        current.Manifest = PluginPackManifest.BuildManifest(values).ToJsonString();
        current.UpdatedAt = now;
        current.Status = PluginPackVersionStatuses.Approved;
        current.ApprovedAt ??= now;
        current.ApprovedBy ??= actor.Id;

        pack.DisplayName = values.DisplayName;
        pack.Category = values.Category;
        pack.Description = values.Description;
        pack.DocsUrl = values.DocsUrl;
        pack.Status = values.Status;
        pack.CurrentVersion = current;
        pack.CurrentVersionId = current.Id;
        pack.UpdatedAt = now;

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
            throw BusinessErrorException.Conflict("plugin_pack_version_conflict", "该插件版本已存在。");
        }

        await WriteAuditAsync("gateway.plugin_pack.updated", pack, current, actor, cancellationToken);
        return ToResponse(pack);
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

        var values = PluginPackManifest.ReadValues(manifest);
        EnsureNotBuiltin(values.Name);

        var pack = await db.GatewayPluginPacks
            .Include(x => x.CurrentVersion)
            .Include(x => x.Versions)
            .FirstOrDefaultAsync(x => x.Name == values.Name && x.DeletedAt == null, cancellationToken);

        if (pack is not null && !request.Replace)
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_conflict",
                $"插件包 {values.Name} 已存在；如需升级请使用 replace。");
        }

        var now = clock.UtcNow;
        var created = pack is null;

        if (pack is null)
        {
            pack = new GatewayPluginPack
            {
                Id = Guid.CreateVersion7(),
                Name = values.Name,
                Source = PluginPackSources.Manual,
                CreatedAt = now,
                CreatedBy = actor.Id,
            };
            db.GatewayPluginPacks.Add(pack);
        }
        else if (pack.Versions.Any(x => x.Version == values.Version))
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_version_conflict",
                $"插件包 {values.Name} 的版本 {values.Version} 已存在，请提升版本号。");
        }

        pack.DisplayName = values.DisplayName;
        pack.Category = values.Category;
        pack.Description = values.Description;
        pack.DocsUrl = values.DocsUrl;
        pack.Status = values.Status;
        pack.UpdatedAt = now;

        var version = NewManifestVersion(pack, values, actor, now);
        pack.Versions.Add(version);
        pack.CurrentVersion = version;
        pack.CurrentVersionId = version.Id;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("plugin_pack_conflict", "同名插件包已存在。");
        }

        await WriteAuditAsync(
            created ? "gateway.plugin_pack.imported" : "gateway.plugin_pack.updated",
            pack,
            version,
            actor,
            cancellationToken);

        return ToResponse(pack);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var pack = await db.GatewayPluginPacks
                       .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("插件包");

        var usedBy = await references.FindAsync(pack.Name, cancellationToken);

        if (usedBy.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "plugin_in_use",
                $"插件包 {pack.Name} 仍被引用：{string.Join('、', usedBy)}。");
        }

        var activeInstallation = await db.GatewayPluginInstallations.AnyAsync(
            x => x.PackId == id
                 && (x.Status == PluginInstallationStatuses.Installed
                     || x.Status == PluginInstallationStatuses.Pending
                     || x.Status == PluginInstallationStatuses.Running
                     || x.Status == PluginInstallationStatuses.RollingBack),
            cancellationToken);

        if (activeInstallation)
        {
            throw BusinessErrorException.Conflict(
                "plugin_in_use",
                "该插件包仍有安装记录；请先卸载所有代理上的插件。");
        }

        await db.GatewayPluginOverrides
            .Where(x => x.PluginName == pack.Name)
            .ExecuteDeleteAsync(cancellationToken);

        var now = clock.UtcNow;
        pack.DeletedAt = now;
        pack.Status = PluginPackStatuses.Disabled;
        pack.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.plugin_pack.deleted", pack, null, actor, cancellationToken);
    }

    internal static GatewayPluginPackVersion NewManifestVersion(
        GatewayPluginPack pack,
        PluginPackValues values,
        Actor actor,
        DateTimeOffset now)
        => new()
        {
            Id = Guid.CreateVersion7(),
            PackId = pack.Id,
            Version = values.Version,
            Manifest = PluginPackManifest.BuildManifest(values).ToJsonString(),
            SignatureStatus = PluginPackSignatureStatuses.Unsigned,
            Status = PluginPackVersionStatuses.Approved,
            UploadedBy = actor.Id,
            UploadedAt = now,
            ApprovedBy = actor.Id,
            ApprovedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };

    private async Task EnsureNameAvailableAsync(string name, CancellationToken cancellationToken)
    {
        var exists = await db.GatewayPluginPacks.AnyAsync(x => x.Name == name, cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("plugin_pack_conflict", $"插件包 {name} 已存在。");
        }
    }

    internal static void EnsureNotBuiltin(string name)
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

    private PluginPackResponse ToResponse(GatewayPluginPack pack)
    {
        var current = pack.CurrentVersion;
        var definition = current is null ? null : PluginPackManifest.ToDefinition(pack, current);

        return new PluginPackResponse(
            pack.Id,
            pack.Name,
            pack.DisplayName,
            definition?.Version ?? string.Empty,
            pack.Category,
            pack.Description,
            definition?.Schema ?? "{}",
            definition?.MetadataSchema,
            definition?.UiSchema,
            definition?.Positions ?? [],
            definition?.EncryptFields ?? [],
            definition?.VersionRange,
            pack.DocsUrl,
            pack.Source,
            pack.Status,
            pack.CreatedAt,
            pack.UpdatedAt,
            RowVersion.Read(db, pack),
            pack.CurrentVersionId,
            current?.SignatureStatus,
            current?.ArchiveCiphertext is { Length: > 0 },
            pack.Versions
                .OrderByDescending(x => x.UploadedAt)
                .Select(x => new PluginPackVersionSummary(
                    x.Id,
                    x.Version,
                    x.Status,
                    x.SignatureStatus,
                    x.ArchiveCiphertext is { Length: > 0 },
                    x.UploadedAt,
                    x.ApprovedAt))
                .ToList());
    }

    private Task WriteAuditAsync(
        string action,
        GatewayPluginPack pack,
        GatewayPluginPackVersion? version,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            pack.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                name = pack.Name,
                version = version?.Version,
                signature = version?.SignatureStatus,
            }),
            actor.IpAddress,
            cancellationToken);
}
