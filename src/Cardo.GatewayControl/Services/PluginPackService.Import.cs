using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginPackService
{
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
}
