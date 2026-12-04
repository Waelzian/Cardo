using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// ACME 证书的系统发布：以当前目标快照为基线，替换或加入一张 ssl 资源，
/// 生成 source=acme、scope=certificates 的发布。只 apply 证书，不改草稿。
/// </summary>
public sealed class CertificateSyncReleaseService(
    CardoDbContext db,
    GatewaySecretProtector protector,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<Guid> CreateAsync(
        GatewayCertificate certificate,
        string keyPem,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var deployment = await db.GatewayDeployments
            .FirstOrDefaultAsync(
                x => x.Id == certificate.DeploymentId && x.DeletedAt == null,
                cancellationToken)
            ?? throw BusinessErrorException.Conflict(
                "deployment_offline",
                "网关实例已下线，不能创建证书系统发布。");

        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.CertificatePush);

        if (deployment.TargetReleaseId != deployment.AppliedReleaseId)
        {
            throw BusinessErrorException.Conflict(
                "deployment_not_converged",
                "该部署存在未收敛发布；证书系统发布将在收敛后重试。");
        }

        var baseSnapshot = await LoadBaseSnapshotAsync(certificate.DeploymentId, cancellationToken);
        var resources = baseSnapshot?.Resources
            .Where(x => !(x.Kind == SnapshotResourceKinds.Ssl && x.ResourceId == certificate.Id.ToString()))
            .ToList() ?? [];

        var ssl = BuildSsl(certificate, keyPem);
        var body = ResourceNormalizer.Serialize(ssl.Body);
        var hash = ResourceNormalizer.HashWithSecrets(ssl.Body, ssl.Secrets);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(certificate.DeploymentId)],
            cancellationToken);

        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == certificate.DeploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "release_in_progress",
                "该部署有进行中的发布，证书系统发布将排队到下一轮。");
        }

        var version = (await db.ConfigSnapshots
            .Where(x => x.DeploymentId == certificate.DeploymentId)
            .MaxAsync(x => (long?)x.Version, cancellationToken) ?? 0) + 1;

        var snapshot = new ConfigSnapshot
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = certificate.DeploymentId,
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

        snapshot.Resources.Add(new SnapshotResource
        {
            SnapshotId = snapshot.Id,
            Kind = SnapshotResourceKinds.Ssl,
            ResourceId = certificate.Id.ToString(),
            Body = body,
            Hash = hash,
            Dependencies = "[]",
        });

        snapshot.ResourceCount = snapshot.Resources.Count;
        snapshot.Hash = Compilation.ResourceNormalizer.HashText(string.Join('\n',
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

        db.SnapshotSecrets.Add(new SnapshotSecret
        {
            Id = Guid.CreateVersion7(),
            SnapshotId = snapshot.Id,
            Kind = SnapshotResourceKinds.Ssl,
            ResourceId = certificate.Id.ToString(),
            FieldPath = "key",
            Ciphertext = protector.ProtectPluginSecret(keyPem),
        });

        var release = new GatewayRelease
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = certificate.DeploymentId,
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
                    new { kind = "ssl", id = certificate.Id.ToString(), action = "issued" },
                },
            }),
            Validation = JsonSerializer.Serialize(new
            {
                blocking = Array.Empty<object>(),
                warnings = Array.Empty<string>(),
            }),
            Note = $"系统发布：ACME 证书 {certificate.Name}。",
            CreatedAt = now,
            CreatedBy = null,
            CreatedByName = "system",
        };

        // 材料已签发但尚未进入数据面；收敛/失败由 CertificateSyncStatusService 回写。
        certificate.Status = CertificateStatuses.SyncPending;
        certificate.SyncReleaseId = release.Id;
        certificate.LastError = null;
        certificate.UpdatedAt = now;

        db.GatewayReleases.Add(release);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.certificate.system_release",
            null,
            "acme",
            "gateway_release",
            release.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = certificate.DeploymentId,
                certificate_id = certificate.Id,
                version,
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
        GatewayCertificate certificate,
        string keyPem)
    {
        var body = new JsonObject
        {
            ["id"] = certificate.Id.ToString(),
            ["type"] = certificate.Usage,
            ["desc"] = certificate.Name,
            ["status"] = 1,
            ["cert"] = ExtractLeaf(certificate),
            ["labels"] = CompileJson.Labels(GatewayLabels.For(
                SnapshotResourceKinds.Ssl,
                certificate.DeploymentId,
                certificate.Id)),
        };

        if (certificate.Usage == CertificateUsages.Server && certificate.Snis.Count > 0)
        {
            body["snis"] = CompileJson.Strings(certificate.Snis);
        }

        if (certificate.SslProtocols.Count > 0)
        {
            body["ssl_protocols"] = CompileJson.Strings(certificate.SslProtocols);
        }

        if (!string.IsNullOrWhiteSpace(certificate.ClientCa))
        {
            body["client"] = new JsonObject
            {
                ["ca"] = certificate.ClientCa,
                ["depth"] = certificate.ClientDepth,
            };
        }

        var material = CertificateMaterialJson.Parse(certificate.Pairs).First();
        return (
            body,
            [new CompiledSecret(
                SnapshotResourceKinds.Ssl,
                certificate.Id.ToString(),
                "key",
                keyPem)]);
    }

    private static string ExtractLeaf(GatewayCertificate certificate)
        => CertificateMaterialJson.Parse(certificate.Pairs).FirstOrDefault()?.Cert
           ?? string.Empty;
}
