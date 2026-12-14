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

/// <summary>插件安装/升级/卸载/回滚/校验的编排：校验、建单、命令、状态聚合。</summary>
public sealed class PluginInstallationService(
    CardoDbContext db,
    PluginPackReferenceService references,
    PluginCatalogService catalog,
    DeploymentCredentialStore credentials,
    Apisix.IGatewayAdminEndpointSelector adminEndpoints,
    AuditEventWriter audit,
    IOptions<GatewayAgentOptions> agentOptions,
    IOptions<PluginPackageOptions> packageOptions,
    IClock clock)
{
    public async Task<PluginInstallationSettingsResponse> GetSettingsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);
        var installed = await CurrentInstalledCountAsync(deploymentId, cancellationToken);
        return new PluginInstallationSettingsResponse(deployment.PluginInstallationsEnabled, installed);
    }

    public async Task<PluginInstallationSettingsResponse> UpdateSettingsAsync(
        Guid deploymentId,
        bool enabled,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);

        // 外部网关不允许通过 Cardo 安装插件；托管网关仍可在关闭状态下重新开启。
        if (deployment.Kind != GatewayKinds.Managed)
        {
            GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.PluginInstall);
        }

        if (deployment.PluginInstallationsEnabled != enabled)
        {
            deployment.PluginInstallationsEnabled = enabled;
            deployment.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                enabled
                    ? "gateway.plugin_installations.enabled"
                    : "gateway.plugin_installations.disabled",
                actor.Id,
                actor.Name,
                "gateway_deployment",
                deployment.Id.ToString(),
                null,
                actor.IpAddress,
                cancellationToken);
        }

        return new PluginInstallationSettingsResponse(
            deployment.PluginInstallationsEnabled,
            await CurrentInstalledCountAsync(deploymentId, cancellationToken));
    }

    public async Task<PluginInstallationListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var rows = await db.GatewayPluginInstallations
            .Where(x => x.DeploymentId == deploymentId)
            .OrderByDescending(x => x.RequestedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        return new PluginInstallationListResponse(
            deploymentId,
            await ToResponsesAsync(rows, cancellationToken));
    }

    public async Task<IReadOnlyList<PluginInstallationStepResponse>> GetStepsAsync(
        Guid installationId,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayPluginInstallations.AnyAsync(
            x => x.Id == installationId,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("插件安装记录");
        }

        var steps = await db.GatewayPluginInstallationSteps
            .Where(x => x.InstallationId == installationId)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return steps.Select(x => new PluginInstallationStepResponse(
            x.Id,
            x.AgentId,
            x.CommandId,
            x.Stage,
            x.Status,
            x.StartedAt,
            x.FinishedAt,
            x.Detail,
            x.Error)).ToList();
    }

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
        var agents = await SelectAgentsAsync(deploymentId, request.AgentIds, cancellationToken);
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
        await CreateCommandsAsync(
            installation,
            agents,
            AgentCommandKinds.PluginInstall,
            BuildInstallPayload(deployment, pack, version, manifest, current),
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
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
                agents = agents.Select(x => x.Name).ToList(),
            }),
            actor.IpAddress,
            cancellationToken);

        return (await ToResponsesAsync([installation], cancellationToken))[0];
    }

    public async Task<PluginInstallationResponse> RequestUninstallAsync(
        Guid deploymentId,
        PluginUninstallRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await RequireEnabledAsync(deploymentId, cancellationToken);
        _ = deployment;
        var pluginName = (request.PluginName ?? string.Empty).Trim();

        if (pluginName.Length == 0)
        {
            throw BusinessErrorException.Invalid("plugin_installation_not_found", "缺少插件名。");
        }

        var usedBy = await references.FindAsync(pluginName, cancellationToken);

        if (usedBy.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "plugin_in_use",
                $"插件仍被引用：{string.Join('、', usedBy)}。");
        }

        await EnsureNoActiveOperationAsync(deploymentId, pluginName, cancellationToken);
        var current = await CurrentInstallationAsync(deploymentId, pluginName, cancellationToken)
                      ?? throw BusinessErrorException.Conflict("plugin_not_installed", "该插件没有 Cardo 安装记录。");

        var agents = await SelectAgentsAsync(deploymentId, null, cancellationToken);
        var now = clock.UtcNow;

        var installation = new GatewayPluginInstallation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            PluginName = pluginName,
            PackId = current.PackId,
            VersionId = current.VersionId,
            PreviousVersionId = current.VersionId,
            Operation = PluginInstallationOperations.Uninstall,
            Status = PluginInstallationStatuses.Running,
            RequestedBy = actor.Id,
            RequestedAt = now,
            Note = Trim(request.Note, 1000),
        };

        db.GatewayPluginInstallations.Add(installation);
        await CreateCommandsAsync(
            installation,
            agents,
            AgentCommandKinds.PluginUninstall,
            new JsonObject
            {
                ["pluginName"] = pluginName,
                ["versionId"] = current.VersionId?.ToString(),
                ["positions"] = new JsonArray(PositionsOf(current.VersionId).Select(x => (JsonNode?)x).ToArray()),
            },
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "gateway.plugin_installation.requested",
            actor.Id,
            actor.Name,
            "gateway_plugin_installation",
            installation.Id.ToString(),
            JsonSerializer.Serialize(new { plugin = pluginName, operation = "uninstall" }),
            actor.IpAddress,
            cancellationToken);

        return (await ToResponsesAsync([installation], cancellationToken))[0];
    }

    public async Task<PluginInstallationResponse> RequestRollbackAsync(
        Guid installationId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var source = await db.GatewayPluginInstallations
                         .FirstOrDefaultAsync(x => x.Id == installationId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("插件安装记录");

        if (source.Status is not (PluginInstallationStatuses.Installed or PluginInstallationStatuses.Failed))
        {
            throw BusinessErrorException.Conflict("plugin_installation_in_progress", "当前状态不能回滚。");
        }

        if (source.PreviousVersionId is null)
        {
            throw BusinessErrorException.Conflict("plugin_rollback_failed", "没有可回滚的历史版本。");
        }

        var deployment = await RequireEnabledAsync(source.DeploymentId, cancellationToken);
        _ = deployment;
        await EnsureNoActiveOperationAsync(source.DeploymentId, source.PluginName, cancellationToken);
        var agents = await SelectAgentsAsync(source.DeploymentId, null, cancellationToken);
        var now = clock.UtcNow;

        var installation = new GatewayPluginInstallation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = source.DeploymentId,
            PluginName = source.PluginName,
            PackId = source.PackId,
            VersionId = source.PreviousVersionId,
            PreviousVersionId = source.VersionId,
            Operation = PluginInstallationOperations.Rollback,
            Status = PluginInstallationStatuses.Running,
            RequestedBy = actor.Id,
            RequestedAt = now,
        };

        db.GatewayPluginInstallations.Add(installation);
        await CreateCommandsAsync(
            installation,
            agents,
            AgentCommandKinds.PluginRollback,
            new JsonObject
            {
                ["pluginName"] = source.PluginName,
                ["versionId"] = source.PreviousVersionId?.ToString(),
                ["positions"] = new JsonArray(PositionsOf(source.PreviousVersionId)
                    .Select(x => (JsonNode?)x).ToArray()),
            },
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "gateway.plugin_installation.requested",
            actor.Id,
            actor.Name,
            "gateway_plugin_installation",
            installation.Id.ToString(),
            JsonSerializer.Serialize(new { plugin = source.PluginName, operation = "rollback" }),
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

    public async Task<PluginInstallationResponse> RequestVerifyAsync(
        Guid installationId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var source = await db.GatewayPluginInstallations
                         .FirstOrDefaultAsync(x => x.Id == installationId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("插件安装记录");

        await RequireEnabledAsync(source.DeploymentId, cancellationToken);
        await EnsureNoActiveOperationAsync(source.DeploymentId, source.PluginName, cancellationToken);
        var agents = await SelectAgentsAsync(source.DeploymentId, null, cancellationToken);
        var now = clock.UtcNow;

        var installation = new GatewayPluginInstallation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = source.DeploymentId,
            PluginName = source.PluginName,
            PackId = source.PackId,
            VersionId = source.VersionId,
            PreviousVersionId = source.PreviousVersionId,
            Operation = PluginInstallationOperations.Verify,
            Status = PluginInstallationStatuses.Running,
            RequestedBy = actor.Id,
            RequestedAt = now,
        };

        db.GatewayPluginInstallations.Add(installation);
        await CreateCommandsAsync(
            installation,
            agents,
            AgentCommandKinds.PluginVerify,
            new JsonObject { ["pluginName"] = source.PluginName },
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return (await ToResponsesAsync([installation], cancellationToken))[0];
    }

    public async Task HandleCommandResultAsync(
        GatewayAgentCommand command,
        CancellationToken cancellationToken)
    {
        if (command.InstallationId is not { } installationId)
        {
            return;
        }

        await PersistStepsAsync(command, cancellationToken);

        var installation = await db.GatewayPluginInstallations
            .FirstOrDefaultAsync(x => x.Id == installationId, cancellationToken);

        if (installation is null || installation.Status != PluginInstallationStatuses.Running)
        {
            return;
        }

        var commands = await db.GatewayAgentCommands
            .Where(x => x.InstallationId == installationId)
            .ToListAsync(cancellationToken);

        if (commands.Any(x => x.Status == AgentCommandStatuses.Failed
                              || x.Status == AgentCommandStatuses.TimedOut
                              || x.Status == AgentCommandStatuses.Canceled)
            && installation.Operation is PluginInstallationOperations.Install
                or PluginInstallationOperations.Rollback)
        {
            await CompensateAsync(installation, commands, cancellationToken);
        }
    }

    public async Task FinalizeAsync(
        GatewayPluginInstallation installation,
        CancellationToken cancellationToken)
    {
        var commands = await db.GatewayAgentCommands
            .Where(x => x.InstallationId == installation.Id)
            .ToListAsync(cancellationToken);

        if (commands.Count == 0 || commands.Any(x => !AgentCommandStatuses.IsTerminal(x.Status)))
        {
            return;
        }

        var anyFailed = commands.Any(x => x.Status != AgentCommandStatuses.Succeeded);
        var now = clock.UtcNow;

        if (anyFailed)
        {
            if (installation.Operation == PluginInstallationOperations.Install
                && commands.Any(x => x.Status == AgentCommandStatuses.Succeeded))
            {
                await CompensateAsync(installation, commands, cancellationToken);
                return;
            }

            installation.Status = PluginInstallationStatuses.Failed;
            installation.Error = "代理执行失败：" + string.Join(
                "；",
                commands.Where(x => x.Status != AgentCommandStatuses.Succeeded)
                    .Select(x => x.Error ?? x.Status));
            installation.FinishedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(installation, "gateway.plugin_installation.failed", cancellationToken);
            return;
        }

        bool loaded;
        try
        {
            loaded = await IsPluginLoadedAsync(installation, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            installation.Status = PluginInstallationStatuses.Failed;
            installation.Error = ex.Message.Length <= 2000 ? ex.Message : ex.Message[..2000];
            installation.FinishedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(installation, "gateway.plugin_installation.failed", cancellationToken);
            return;
        }

        if (installation.Operation == PluginInstallationOperations.Uninstall)
        {
            if (loaded)
            {
                installation.Status = PluginInstallationStatuses.Inconsistent;
                installation.Error = "APISIX 仍报告插件已装载；请检查配置与容器。";
            }
            else
            {
                installation.Status = PluginInstallationStatuses.Removed;
            }

            installation.FinishedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(
                installation,
                installation.Status == PluginInstallationStatuses.Removed
                    ? "gateway.plugin_installation.uninstalled"
                    : "gateway.plugin_installation.inconsistent",
                cancellationToken);
            return;
        }

        if (!loaded)
        {
            if (installation.Operation is PluginInstallationOperations.Install
                or PluginInstallationOperations.Rollback)
            {
                await CompensateAsync(installation, commands, cancellationToken, "安装后探测不到插件。");
                return;
            }

            installation.Status = PluginInstallationStatuses.Failed;
            installation.Error = "APISIX 未报告插件已装载。";
            installation.FinishedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(installation, "gateway.plugin_installation.failed", cancellationToken);
            return;
        }

        installation.Status = PluginInstallationStatuses.Installed;
        installation.FinishedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(installation, "gateway.plugin_installation.installed", cancellationToken);
    }

    public async Task SyncDriftAsync(
        GatewayAgent agent,
        JsonElement? managedPlugins,
        JsonElement? streamProxy,
        CancellationToken cancellationToken)
    {
        _ = agent;
        _ = managedPlugins;
        _ = streamProxy;
        await Task.CompletedTask;
    }

    private async Task CompensateAsync(
        GatewayPluginInstallation installation,
        IReadOnlyList<GatewayAgentCommand> commands,
        CancellationToken cancellationToken,
        string? reason = null)
    {
        var succeededAgents = commands
            .Where(x => x.Status == AgentCommandStatuses.Succeeded)
            .Select(x => x.AgentId)
            .Distinct()
            .ToList();

        if (succeededAgents.Count == 0)
        {
            installation.Status = PluginInstallationStatuses.Failed;
            installation.Error = reason ?? "全部代理执行失败。";
            installation.FinishedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(installation, "gateway.plugin_installation.failed", cancellationToken);
            return;
        }

        installation.Status = PluginInstallationStatuses.RollingBack;
        installation.Error = reason;

        foreach (var agentId in succeededAgents)
        {
            db.GatewayAgentCommands.Add(new GatewayAgentCommand
            {
                Id = Guid.CreateVersion7(),
                AgentId = agentId,
                DeploymentId = installation.DeploymentId,
                InstallationId = installation.Id,
                Kind = AgentCommandKinds.PluginRollback,
                Payload = new JsonObject
                {
                    ["pluginName"] = installation.PluginName,
                    ["positions"] = new JsonArray(PositionsOf(installation.VersionId)
                        .Select(x => (JsonNode?)x).ToArray()),
                }.ToJsonString(),
                Status = AgentCommandStatuses.Queued,
                CreatedAt = clock.UtcNow,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(installation, "gateway.plugin_installation.compensating", cancellationToken);
    }

    private async Task CreateCommandsAsync(
        GatewayPluginInstallation installation,
        IReadOnlyList<GatewayAgent> agents,
        string kind,
        JsonObject payload,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var agent in agents)
        {
            var command = new GatewayAgentCommand
            {
                Id = Guid.CreateVersion7(),
                AgentId = agent.Id,
                DeploymentId = installation.DeploymentId,
                InstallationId = installation.Id,
                Kind = kind,
                Payload = payload.ToJsonString(),
                Status = AgentCommandStatuses.Queued,
                CreatedAt = now,
            };

            db.GatewayAgentCommands.Add(command);
        }

        await Task.CompletedTask;
    }

    private JsonObject BuildInstallPayload(
        GatewayDeployment deployment,
        GatewayPluginPack pack,
        GatewayPluginPackVersion version,
        JsonObject manifest,
        GatewayPluginInstallation? current)
    {
        var positions = (manifest["positions"] as JsonArray)?
            .Select(x => x?.GetValue<string>() ?? string.Empty)
            .Where(x => x.Length > 0)
            .ToList() ?? [];

        var key = version.SigningKeyId is null
            ? null
            : db.GatewayPluginSigningKeys
                .AsNoTracking()
                .FirstOrDefault(x => x.KeyId == version.SigningKeyId);

        return new JsonObject
        {
            ["pluginName"] = pack.Name,
            ["version"] = version.Version,
            ["versionId"] = version.Id.ToString(),
            ["packId"] = pack.Id.ToString(),
            ["sha256"] = version.ArchiveSha256,
            ["positions"] = new JsonArray(positions.Select(x => (JsonNode?)x).ToArray()),
            ["signature"] = key is null
                ? null
                : new JsonObject
                {
                    ["keyId"] = key.KeyId,
                    ["publicKey"] = key.PublicKey,
                    ["value"] = version.Signature,
                },
            ["archiveUrl"] = $"/agent/v1/packages/{version.Id}",
            ["knownHttpPlugins"] = KnownPlugins(deployment.Id, stream: false),
            ["knownStreamPlugins"] = KnownPlugins(deployment.Id, stream: true),
            ["previousVersionId"] = current?.VersionId?.ToString(),
        };
    }

    private JsonArray KnownPlugins(Guid deploymentId, bool stream)
    {
        var prefix = "stream:";
        var names = db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .Select(x => x.Name)
            .ToList()
            .Where(x => stream ? x.StartsWith(prefix, StringComparison.Ordinal)
                : !x.StartsWith(prefix, StringComparison.Ordinal))
            .Select(x => stream ? x[prefix.Length..] : x)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        return new JsonArray(names.Select(x => (JsonNode?)x).ToArray());
    }

    private IReadOnlyList<string> PositionsOf(Guid? versionId)
    {
        if (versionId is null)
        {
            return [];
        }

        var version = db.GatewayPluginPackVersions
            .AsNoTracking()
            .FirstOrDefault(x => x.Id == versionId);

        return version is null
            ? []
            : ParseManifest(version.Manifest)["positions"] is JsonArray positions
                ? positions.Select(x => x?.GetValue<string>() ?? string.Empty)
                    .Where(x => x.Length > 0)
                    .ToList()
                : [];
    }

    private async Task<bool> IsPluginLoadedAsync(
        GatewayPluginInstallation installation,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(installation.DeploymentId, cancellationToken);
        _ = await catalog.SyncAsync(
            deployment,
            await ConnectionAsync(deployment, cancellationToken),
            cancellationToken);

        return await db.GatewayPluginCatalogEntries.AnyAsync(
            x => x.DeploymentId == deployment.Id
                 && (x.Name == installation.PluginName
                     || x.Name == $"stream:{installation.PluginName}"),
            cancellationToken);
    }

    private async Task<Apisix.ApisixConnection> ConnectionAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        var keys = await credentials.FindAsync(deployment.Id, cancellationToken)
            ?? throw BusinessErrorException.Conflict("deployment_credential_missing", "部署缺少 Admin 凭据。");

        return new Apisix.ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
    }

    private async Task PersistStepsAsync(
        GatewayAgentCommand command,
        CancellationToken cancellationToken)
    {
        if (command.InstallationId is not { } installationId || command.Result is null)
        {
            return;
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(command.Result);
        }
        catch (JsonException)
        {
            return;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("steps", out var steps)
                || steps.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var step in steps.EnumerateArray())
            {
                var stage = step.TryGetProperty("stage", out var stageValue)
                    ? stageValue.GetString() ?? "unknown"
                    : "unknown";
                var status = step.TryGetProperty("status", out var statusValue)
                    ? statusValue.GetString() ?? "unknown"
                    : "unknown";

                db.GatewayPluginInstallationSteps.Add(new GatewayPluginInstallationStep
                {
                    Id = Guid.CreateVersion7(),
                    InstallationId = installationId,
                    AgentId = command.AgentId,
                    CommandId = command.Id,
                    Stage = stage.Length <= 40 ? stage : stage[..40],
                    Status = status is "succeeded" or "failed" or "skipped" or "running" ? status : "failed",
                    Detail = step.TryGetProperty("detail", out var detail)
                        ? Truncate(detail.GetRawText(), 8000)
                        : null,
                    Error = step.TryGetProperty("error", out var error)
                        ? Truncate(error.GetString(), 2000)
                        : null,
                    StartedAt = command.ClaimedAt,
                    FinishedAt = command.FinishedAt,
                    CreatedAt = clock.UtcNow,
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<GatewayAgent>> SelectAgentsAsync(
        Guid deploymentId,
        IReadOnlyList<Guid>? agentIds,
        CancellationToken cancellationToken)
    {
        var offlineAfter = clock.UtcNow.AddSeconds(-agentOptions.Value.OfflineAfterSeconds);
        var query = db.GatewayAgents
            .Where(x => x.DeploymentId == deploymentId && x.Status == GatewayAgentStatuses.Active);

        if (agentIds is { Count: > 0 })
        {
            query = query.Where(x => agentIds.Contains(x.Id));
        }

        var agents = await query.OrderBy(x => x.Name).ToListAsync(cancellationToken);

        if (agents.Count == 0)
        {
            throw BusinessErrorException.Conflict("plugin_installation_agent_offline", "没有可用代理。");
        }

        var offline = agents.Where(x => x.LastSeenAt is null || x.LastSeenAt < offlineAfter).ToList();

        if (offline.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "plugin_installation_agent_offline",
                $"代理离线：{string.Join('、', offline.Select(x => x.Name))}。");
        }

        var unsupported = agents.Where(x => !SupportsPodman(x.Capabilities)).ToList();

        if (unsupported.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "agent_capability_unsupported",
                $"代理未上报可用的 Podman 执行器：{string.Join('、', unsupported.Select(x => x.Name))}。");
        }

        return agents;
    }

    private static bool SupportsPodman(string capabilities)
    {
        try
        {
            using var document = JsonDocument.Parse(capabilities);

            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("executors", out var executors)
                || executors.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            return executors.EnumerateArray().Any(x =>
                x.TryGetProperty("kind", out var kind)
                && string.Equals(kind.GetString(), "podman", StringComparison.OrdinalIgnoreCase)
                && x.TryGetProperty("available", out var available)
                && available.ValueKind == JsonValueKind.True);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task EnsureNoActiveOperationAsync(
        Guid deploymentId,
        string pluginName,
        CancellationToken cancellationToken)
    {
        var active = await db.GatewayPluginInstallations.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.PluginName == pluginName
                 && (x.Status == PluginInstallationStatuses.Pending
                     || x.Status == PluginInstallationStatuses.Running
                     || x.Status == PluginInstallationStatuses.RollingBack),
            cancellationToken);

        if (active)
        {
            throw BusinessErrorException.Conflict("plugin_installation_in_progress", "该插件有进行中的操作。");
        }
    }

    private async Task<GatewayPluginInstallation?> CurrentInstallationAsync(
        Guid deploymentId,
        string pluginName,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginInstallations
            .Where(x => x.DeploymentId == deploymentId
                        && x.PluginName == pluginName
                        && (x.Status == PluginInstallationStatuses.Installed
                            || x.Status == PluginInstallationStatuses.Removed))
            .OrderByDescending(x => x.FinishedAt ?? x.RequestedAt)
            .ToListAsync(cancellationToken);

        return rows.FirstOrDefault() is { Status: PluginInstallationStatuses.Installed } installed
            ? installed
            : null;
    }

    private async Task<int> CurrentInstalledCountAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginInstallations
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        return rows
            .Where(x => x.Status is PluginInstallationStatuses.Installed or PluginInstallationStatuses.Removed)
            .GroupBy(x => x.PluginName)
            .Count(g => g.OrderByDescending(x => x.FinishedAt ?? x.RequestedAt)
                .First().Status == PluginInstallationStatuses.Installed);
    }

    private async Task<GatewayDeployment> RequireEnabledAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);
        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.PluginInstall);

        if (!deployment.PluginInstallationsEnabled)
        {
            throw BusinessErrorException.Conflict(
                "plugin_installation_disabled",
                "该部署未开启插件安装；请先在部署设置中开启。");
        }

        return deployment;
    }

    private async Task<GatewayDeployment> LoadDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayDeployments
               .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

    private static JsonObject ParseManifest(string manifest)
    {
        try
        {
            return JsonNode.Parse(manifest) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    private async Task<IReadOnlyList<PluginInstallationResponse>> ToResponsesAsync(
        IReadOnlyList<GatewayPluginInstallation> rows,
        CancellationToken cancellationToken)
    {
        var ids = rows.Select(x => x.Id).ToList();
        var commands = await db.GatewayAgentCommands
            .Where(x => x.InstallationId != null && ids.Contains(x.InstallationId.Value))
            .ToListAsync(cancellationToken);
        var agentIds = commands.Select(x => x.AgentId).Distinct().ToList();
        var agentRows = await db.GatewayAgents
            .Where(x => agentIds.Contains(x.Id))
            .ToListAsync(cancellationToken);
        var versions = await db.GatewayPluginPackVersions
            .AsNoTracking()
            .Where(x => rows.Select(y => y.VersionId).Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Version, cancellationToken);

        return rows.Select(row => new PluginInstallationResponse(
            row.Id,
            row.DeploymentId,
            row.PluginName,
            row.PackId,
            row.VersionId,
            row.VersionId is { } versionId ? versions.GetValueOrDefault(versionId) : null,
            row.PreviousVersionId,
            row.Operation,
            row.Status,
            row.RequestedAt,
            row.FinishedAt,
            row.Error,
            row.Note,
            commands
                .Where(x => x.InstallationId == row.Id)
                .Select(x => new PluginInstallationAgentStatus(
                    x.AgentId,
                    agentRows.FirstOrDefault(a => a.Id == x.AgentId)?.Name ?? "unknown",
                    x.Status,
                    x.Error))
                .ToList())).ToList();
    }

    private async Task AuditAsync(
        GatewayPluginInstallation installation,
        string action,
        CancellationToken cancellationToken)
        => await audit.WriteAsync(
            action,
            installation.RequestedBy,
            "gateway-installation",
            "gateway_plugin_installation",
            installation.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                plugin = installation.PluginName,
                operation = installation.Operation,
                status = installation.Status,
                error = installation.Error,
            }),
            null,
            cancellationToken);

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    private static string Truncate(string? value, int max)
        => value is null ? string.Empty : value.Length <= max ? value : value[..max];
}
