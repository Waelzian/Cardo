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
public sealed partial class PluginPackService(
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
}
