using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginInstallationService
{
    public async Task<PluginInstallationResponse> RequestInstallAsync(
        Guid deploymentId,
        PluginInstallRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await RequireEnabledAsync(deploymentId, cancellationToken);
        var pack = await db.GatewayPluginPacks
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == request.PackId && x.DeletedAt == null, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("插件包");

        var version = await db.GatewayPluginPackVersions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(
                              x => x.Id == request.VersionId && x.PackId == pack.Id,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("插件版本");

        if (version.Status != PluginPackVersionStatuses.Approved)
        {
            throw BusinessErrorException.Conflict("plugin_pack_version_status", "只有已批准版本可以安装。");
        }

        if (version.ArchiveCiphertext is not { Length: > 0 })
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_missing", "该版本没有二进制归档。");
        }

        if (packageOptions.Value.RequireSignature
            && version.SignatureStatus != PluginPackSignatureStatuses.Valid)
        {
            throw BusinessErrorException.Invalid("plugin_pack_signature_required", "当前环境要求签名插件包。");
        }

        var manifest = ParseManifest(version.Manifest);
        var range = PluginPackManifest.ReadString(manifest, "apisixVersionRange");

        if (!PluginVersionRange.Satisfies(range, deployment.ApisixVersion))
        {
            throw BusinessErrorException.Conflict(
                "plugin_apisix_version_mismatch",
                $"插件要求 APISIX {range}，当前为 {deployment.ApisixVersion ?? "未探测"}。");
        }

        await EnsureNoActiveOperationAsync(deploymentId, pack.Name, cancellationToken);
        var targets = await targetPlanner.PlanAsync(
            deploymentId,
            request.AgentIds,
            GatewayRuntimeOperations.PluginInstall,
            cancellationToken);
        var current = await CurrentInstallationAsync(deploymentId, pack.Name, cancellationToken);

        if (current?.VersionId == version.Id)
        {
            throw BusinessErrorException.Conflict("plugin_already_installed", "该版本已安装。");
        }

        var loaded = await db.GatewayPluginCatalogEntries.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && (x.Name == pack.Name || x.Name == $"stream:{pack.Name}"),
            cancellationToken);

        var everManaged = await db.GatewayPluginInstallations.AnyAsync(
            x => x.DeploymentId == deploymentId && x.PluginName == pack.Name,
            cancellationToken);

        if (loaded && !everManaged)
        {
            throw BusinessErrorException.Conflict(
                "plugin_already_loaded",
                "数据面已装载同名插件且不是 Cardo 安装的；请先手工卸载或改名。");
        }

        var now = clock.UtcNow;
        var installation = new GatewayPluginInstallation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            PluginName = pack.Name,
            PackId = pack.Id,
            VersionId = version.Id,
            PreviousVersionId = current?.VersionId,
            Operation = PluginInstallationOperations.Install,
            Status = PluginInstallationStatuses.Running,
            RequestedBy = actor.Id,
            RequestedAt = now,
            Note = Trim(request.Note, 1000),
        };

        db.GatewayPluginInstallations.Add(installation);
        await targetPlanner.CreateCommandsAsync(
            installation,
            targets,
            AgentCommandKinds.PluginInstall,
            BuildInstallPayload(deployment, pack, version, manifest, current),
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        sessions.NotifyAgents(targets.Targets.Select(x => x.Agent.Id));
        await audit.WriteAsync(
            "gateway.plugin_installation.requested",
            actor.Id,
            actor.Name,
            "gateway_plugin_installation",
            installation.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                plugin = pack.Name,
                version = version.Version,
                operation = installation.Operation,
                agents = targets.Targets.Select(x => x.Agent.Name).ToList(),
                instances = targets.Targets
                    .Where(x => x.Instance is not null)
                    .Select(x => x.Instance!.Name)
                    .ToList(),
                skipped = targets.Skipped.Select(x => new { x.Name, x.ReasonCode }).ToList(),
            }),
            actor.IpAddress,
            cancellationToken);

        return (await ToResponsesAsync([installation], cancellationToken))[0];
    }

    public async Task<PluginInstallationResponse> RetryAsync(
        Guid installationId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var source = await db.GatewayPluginInstallations
                         .AsNoTracking()
                         .FirstOrDefaultAsync(x => x.Id == installationId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("插件安装记录");

        if (source.VersionId is null)
        {
            throw BusinessErrorException.Conflict("plugin_installation_not_found", "该操作没有可重试的版本。");
        }

        return await RequestInstallAsync(
            source.DeploymentId,
            new PluginInstallRequest(source.PackId, source.VersionId.Value, null, "retry"),
            actor,
            cancellationToken);
    }
}
