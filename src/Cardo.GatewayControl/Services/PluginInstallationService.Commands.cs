using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginInstallationService
{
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
                    InstanceId = command.InstanceId,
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
}
