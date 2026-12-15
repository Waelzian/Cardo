using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginPackService
{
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
