using System.Security.Cryptography;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginPackVersionService
{
    public async Task<PluginPackVersionResponse> ApproveAsync(
        Guid packId,
        Guid versionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);

        if (version.Status != PluginPackVersionStatuses.Uploaded)
        {
            throw BusinessErrorException.Conflict("plugin_pack_version_status", "只有待审批版本可以批准。");
        }

        if (options.Value.RequireDualApproval && version.UploadedBy == actor.Id)
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_self_approval",
                "上传人不能批准自己的插件包，需要另一位网关写入用户审批。");
        }

        if (options.Value.RequireSignature
            && version.SignatureStatus != PluginPackSignatureStatuses.Valid)
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_signature_required",
                "当前环境要求签名插件包。");
        }

        var now = clock.UtcNow;
        version.Status = PluginPackVersionStatuses.Approved;
        version.ApprovedBy = actor.Id;
        version.ApprovedAt = now;
        version.UpdatedAt = now;
        await RecomputeCurrentAsync(pack, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_pack.version_approved",
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            pack.Id.ToString(),
            JsonSerializer.Serialize(new { name = pack.Name, version = version.Version }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(pack, version);
    }

    public async Task<PluginPackVersionResponse> RevokeAsync(
        Guid packId,
        Guid versionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);

        if (version.Status != PluginPackVersionStatuses.Approved)
        {
            throw BusinessErrorException.Conflict("plugin_pack_version_status", "只有已批准版本可以撤销。");
        }

        var now = clock.UtcNow;
        version.Status = PluginPackVersionStatuses.Revoked;
        version.UpdatedAt = now;
        await RecomputeCurrentAsync(pack, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_pack.version_revoked",
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            pack.Id.ToString(),
            JsonSerializer.Serialize(new { name = pack.Name, version = version.Version }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(pack, version);
    }

    public async Task DeleteAsync(
        Guid packId,
        Guid versionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);

        if (version.Status != PluginPackVersionStatuses.Uploaded)
        {
            throw BusinessErrorException.Conflict("plugin_pack_version_status", "只有待审批版本可以删除。");
        }

        var installed = await db.GatewayPluginInstallations.AnyAsync(
            x => x.VersionId == versionId && x.Status != PluginInstallationStatuses.Removed,
            cancellationToken);

        if (installed)
        {
            throw BusinessErrorException.Conflict("plugin_in_use", "该版本已有安装记录。");
        }

        db.GatewayPluginPackVersions.Remove(version);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_pack.version_deleted",
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            pack.Id.ToString(),
            JsonSerializer.Serialize(new { name = pack.Name, version = version.Version }),
            actor.IpAddress,
            cancellationToken);
    }

    public async Task<(byte[] Archive, string FileName)> ReadArchiveAsync(
        Guid packId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);

        if (version.ArchiveCiphertext is not { Length: > 0 })
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_missing", "该版本没有二进制归档。");
        }

        var archive = protector.UnprotectPluginArchive(version.ArchiveCiphertext);

        if (!string.Equals(
                Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant(),
                version.ArchiveSha256,
                StringComparison.Ordinal))
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_corrupt", "插件归档校验失败。");
        }

        return (archive, $"{pack.Name}-{version.Version}.tar.gz");
    }
}
