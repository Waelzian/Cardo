using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayCertificatePushService
{
    private async Task<ConfigSnapshot?> LoadBaseSnapshotAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var targetId = await db.GatewayDeployments
            .Where(x => x.Id == deploymentId && x.DeletedAt == null)
            .Select(x => x.AppliedReleaseId)
            .FirstOrDefaultAsync(cancellationToken);

        if (targetId is null)
        {
            return null;
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == targetId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        return snapshotId is null
            ? null
            : await db.ConfigSnapshots
                .AsNoTracking()
                .Include(x => x.Resources)
                .FirstOrDefaultAsync(x => x.Id == snapshotId, cancellationToken);
    }

    private async Task<GatewayRelease> StageReleaseAsync(
        GatewayCertificateBinding binding,
        GatewayDeployment deployment,
        ConfigSnapshot? baseSnapshot,
        List<SnapshotResource> resources,
        JsonObject? sslBody,
        IReadOnlyList<CompiledSecret> secrets,
        bool remove,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var version = (await db.ConfigSnapshots
            .Where(x => x.DeploymentId == binding.DeploymentId)
            .MaxAsync(x => (long?)x.Version, cancellationToken) ?? 0) + 1;

        var snapshot = new ConfigSnapshot
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = binding.DeploymentId,
            Version = version,
            Source = SnapshotSources.Acme,
            Hash = string.Empty,
            Baseline = baseSnapshot?.Baseline ?? "{}",
            RoutePolicies = baseSnapshot?.RoutePolicies ?? "[]",
            CreatedAt = now,
        };

        foreach (var resource in resources)
        {
            snapshot.Resources.Add(new SnapshotResource
            {
                SnapshotId = snapshot.Id,
                Kind = resource.Kind,
                ResourceId = resource.ResourceId,
                Body = resource.Body,
                Hash = resource.Hash,
                Dependencies = resource.Dependencies,
            });
        }

        if (sslBody is not null)
        {
            snapshot.Resources.Add(new SnapshotResource
            {
                SnapshotId = snapshot.Id,
                Kind = SnapshotResourceKinds.Ssl,
                ResourceId = binding.Id.ToString(),
                Body = ResourceNormalizer.Serialize(sslBody),
                Hash = ResourceNormalizer.HashWithSecrets(sslBody, secrets),
                Dependencies = "[]",
            });
        }

        snapshot.ResourceCount = snapshot.Resources.Count;
        snapshot.Hash = ComputeSnapshotHash(snapshot.Resources);
        db.ConfigSnapshots.Add(snapshot);

        await CopyBaseSecretsAsync(baseSnapshot, snapshot.Id, resources, cancellationToken);

        foreach (var secret in secrets)
        {
            db.SnapshotSecrets.Add(new SnapshotSecret
            {
                Id = Guid.CreateVersion7(),
                SnapshotId = snapshot.Id,
                Kind = secret.Kind,
                ResourceId = secret.ResourceId,
                FieldPath = secret.FieldPath,
                Ciphertext = protector.ProtectPluginSecret(secret.Value),
            });
        }

        var release = new GatewayRelease
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = binding.DeploymentId,
            SnapshotId = snapshot.Id,
            Version = version,
            Status = ReleaseStatuses.Queued,
            Source = SnapshotSources.Acme,
            Scope = ReleaseScopes.Certificates,
            PreviousReleaseId = deployment.AppliedReleaseId,
            ChangeCount = 1,
            Diff = JsonSerializer.Serialize(new
            {
                items = new[]
                {
                    new
                    {
                        kind = "ssl",
                        id = binding.Id.ToString(),
                        action = remove ? "removed" : "issued",
                    },
                },
            }),
            Validation = JsonSerializer.Serialize(new
            {
                blocking = Array.Empty<object>(),
                warnings = Array.Empty<string>(),
            }),
            Note = remove
                ? $"系统发布：移除证书绑定 {binding.Name}。"
                : $"系统发布：证书绑定 {binding.Name}。",
            CreatedAt = now,
            CreatedBy = null,
            CreatedByName = "system",
        };

        db.GatewayReleases.Add(release);
        return release;
    }

    private async Task CopyBaseSecretsAsync(
        ConfigSnapshot? baseSnapshot,
        Guid snapshotId,
        IReadOnlyList<SnapshotResource> resources,
        CancellationToken cancellationToken)
    {
        if (baseSnapshot is null)
        {
            return;
        }

        var baseSecrets = await db.SnapshotSecrets
            .AsNoTracking()
            .Where(x => x.SnapshotId == baseSnapshot.Id)
            .ToListAsync(cancellationToken);

        foreach (var secret in baseSecrets)
        {
            var stillPresent = resources.Any(x => x.Kind == secret.Kind
                                                  && x.ResourceId == secret.ResourceId);

            if (!stillPresent)
            {
                continue;
            }

            db.SnapshotSecrets.Add(new SnapshotSecret
            {
                Id = Guid.CreateVersion7(),
                SnapshotId = snapshotId,
                Kind = secret.Kind,
                ResourceId = secret.ResourceId,
                FieldPath = secret.FieldPath,
                Ciphertext = secret.Ciphertext,
            });
        }
    }

    private static string ComputeSnapshotHash(IEnumerable<SnapshotResource> resources)
        => ResourceNormalizer.HashText(string.Join('\n',
            resources
                .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                .ThenBy(x => x.ResourceId, StringComparer.Ordinal)
                .Select(x => $"{x.Kind}:{x.ResourceId}:{x.Hash}")));
}
