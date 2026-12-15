using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 证书绑定的系统发布：以当前已生效快照为基线，加入/移除一张 ssl 资源，
/// 生成 source=acme、scope=certificates 的发布。证书材料由平台证书中心提供，
/// 本服务只负责网关数据面语义。
/// </summary>
public sealed class GatewayCertificatePushService(
    CardoDbContext db,
    ICertificateQuery certificates,
    GatewaySecretProtector protector,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<Guid> PushAsync(Guid bindingId, CancellationToken cancellationToken)
        => await CreateReleaseAsync(bindingId, remove: false, cancellationToken);

    public async Task<Guid> RemoveAsync(Guid bindingId, CancellationToken cancellationToken)
        => await CreateReleaseAsync(bindingId, remove: true, cancellationToken);

    private async Task<Guid> CreateReleaseAsync(
        Guid bindingId,
        bool remove,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var binding = await db.GatewayCertificateBindings
            .FirstOrDefaultAsync(x => x.Id == bindingId, cancellationToken)
            ?? throw BusinessErrorException.NotFound("证书绑定");

        var deployment = await db.GatewayDeployments
            .FirstOrDefaultAsync(
                x => x.Id == binding.DeploymentId && x.DeletedAt == null,
                cancellationToken)
            ?? throw BusinessErrorException.Conflict(
                "deployment_offline",
                "网关实例已下线，不能创建证书系统发布。");

        if (!remove)
        {
            GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.CertificatePush);
        }

        if (binding.SyncReleaseId is not null)
        {
            throw BusinessErrorException.Conflict(
                "binding_sync_in_progress",
                "该证书绑定已有进行中的系统发布。");
        }

        if (deployment.TargetReleaseId != deployment.AppliedReleaseId)
        {
            throw BusinessErrorException.Conflict(
                "deployment_not_converged",
                "该部署存在未收敛发布；证书系统发布将在收敛后重试。");
        }

        var baseSnapshot = await LoadBaseSnapshotAsync(binding.DeploymentId, cancellationToken);
        var resources = baseSnapshot?.Resources
            .Where(x => !(x.Kind == SnapshotResourceKinds.Ssl && x.ResourceId == binding.Id.ToString()))
            .ToList() ?? [];

        JsonObject? sslBody = null;
        IReadOnlyList<CompiledSecret> secrets = [];

        if (!remove)
        {
            var materials = await certificates.GetMaterialsAsync([binding.CertificateId], cancellationToken);

            if (!materials.TryGetValue(binding.CertificateId, out var pairs) || pairs.Count == 0)
            {
                throw BusinessErrorException.Conflict(
                    "certificate_without_material",
                    "证书尚未签发或材料不可用。");
            }

            (sslBody, secrets) = BuildSsl(binding, pairs);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(binding.DeploymentId)],
            cancellationToken);

        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == binding.DeploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "release_in_progress",
                "该部署有进行中的发布，证书系统发布将排队到下一轮。");
        }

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
            var body = ResourceNormalizer.Serialize(sslBody);
            var hash = ResourceNormalizer.HashWithSecrets(sslBody, secrets);

            snapshot.Resources.Add(new SnapshotResource
            {
                SnapshotId = snapshot.Id,
                Kind = SnapshotResourceKinds.Ssl,
                ResourceId = binding.Id.ToString(),
                Body = body,
                Hash = hash,
                Dependencies = "[]",
            });
        }

        snapshot.ResourceCount = snapshot.Resources.Count;
        snapshot.Hash = ResourceNormalizer.HashText(string.Join('\n',
            snapshot.Resources
                .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                .ThenBy(x => x.ResourceId, StringComparer.Ordinal)
                .Select(x => $"{x.Kind}:{x.ResourceId}:{x.Hash}")));

        db.ConfigSnapshots.Add(snapshot);

        if (baseSnapshot is not null)
        {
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
                    SnapshotId = snapshot.Id,
                    Kind = secret.Kind,
                    ResourceId = secret.ResourceId,
                    FieldPath = secret.FieldPath,
                    Ciphertext = secret.Ciphertext,
                });
            }
        }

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

        binding.Status = CertificateBindingStatuses.Syncing;
        binding.SyncReleaseId = release.Id;
        binding.LastError = null;
        binding.UpdatedAt = now;

        db.GatewayReleases.Add(release);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.certificate_binding.system_release",
            null,
            "system",
            "gateway_certificate_binding",
            binding.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = binding.DeploymentId,
                certificate_id = binding.CertificateId,
                version,
                action = remove ? "removed" : "issued",
            }),
            null,
            cancellationToken);

        return release.Id;
    }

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
                .Include(x => x.Resources)
                .FirstOrDefaultAsync(x => x.Id == snapshotId, cancellationToken);
    }

    private static (JsonObject Body, IReadOnlyList<CompiledSecret> Secrets) BuildSsl(
        GatewayCertificateBinding binding,
        IReadOnlyList<CertificatePairMaterial> pairs)
    {
        var first = pairs[0];
        var labels = GatewayLabels.For(
            SnapshotResourceKinds.Ssl,
            binding.DeploymentId,
            binding.Id);
        labels["cardo-material-version"] = binding.MaterialVersion.ToString();

        var body = new JsonObject
        {
            ["id"] = binding.Id.ToString(),
            ["type"] = binding.Usage,
            ["desc"] = binding.Name,
            ["status"] = 1,
            ["cert"] = first.Cert,
            ["labels"] = CompileJson.Labels(labels),
        };

        var secrets = new List<CompiledSecret>
        {
            new(SnapshotResourceKinds.Ssl, binding.Id.ToString(), "key", first.Key),
        };

        if (binding.Usage == CertificateUsages.Server)
        {
            body["snis"] = CompileJson.Strings(binding.Snis);

            if (binding.SslProtocols.Count > 0)
            {
                body["ssl_protocols"] = CompileJson.Strings(binding.SslProtocols);
            }

            if (!string.IsNullOrWhiteSpace(binding.ClientCa))
            {
                body["client"] = new JsonObject
                {
                    ["ca"] = binding.ClientCa,
                    ["depth"] = binding.ClientDepth,
                };
            }
        }

        if (pairs.Count > 1)
        {
            var certs = new JsonArray();

            for (var i = 1; i < pairs.Count; i++)
            {
                certs.Add(pairs[i].Cert);
                secrets.Add(new CompiledSecret(
                    SnapshotResourceKinds.Ssl,
                    binding.Id.ToString(),
                    $"keys[{i - 1}]",
                    pairs[i].Key));
            }

            body["certs"] = certs;
        }

        return (body, secrets);
    }
}
