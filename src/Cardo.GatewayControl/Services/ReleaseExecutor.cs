using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 发布执行器：远程预检 → 设置目标发布 → 抢部署租约 → 读取 observed → 资源级 apply
/// → 读回验证 → 更新 observed 与 route_policies → converged；失败按步骤补偿。
/// 系统发布（仅证书/仅凭据）只 apply 对应 kind，不切换 route_policies。
/// </summary>
public sealed class ReleaseExecutor(
    CardoDbContext db,
    DeploymentService deployments,
    DeploymentCredentialStore credentials,
    ApisixObservedReader observedReader,
    ApisixPrecheckService precheck,
    ReleaseApplier applier,
    ReleaseVerification verification,
    ReleaseCompensation compensation,
    RoutePolicySwitcher policies,
    PluginSchemaStore pluginSchemas,
    GatewaySecretProtector protector,
    ClusterLeaseStore leases,
    AuditEventWriter audit,
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<ReleaseExecutor> logger)
{
    public async Task ExecuteAsync(Guid releaseId, string executorId, CancellationToken cancellationToken)
    {
        var release = await db.GatewayReleases
            .Include(x => x.Steps)
            .FirstOrDefaultAsync(x => x.Id == releaseId, cancellationToken);

        if (release is null || release.Status != ReleaseStatuses.Applying)
        {
            return;
        }

        var deployment = await deployments.FindAsync(release.DeploymentId, cancellationToken);
        var keys = await credentials.FindAsync(release.DeploymentId, cancellationToken);
        var snapshot = release.SnapshotId is { } snapshotId
            ? await db.ConfigSnapshots
                .Include(x => x.Resources)
                .FirstOrDefaultAsync(x => x.Id == snapshotId, cancellationToken)
            : null;

        if (keys is null || snapshot is null)
        {
            await BlockAsync(release, [new CompileIssue("credential_missing", "缺少部署凭据或快照。")], [], cancellationToken);
            return;
        }

        var desired = await LoadDesiredAsync(snapshot, release.Scope, cancellationToken);

        if (desired is null)
        {
            await InconsistentAsync(release, deployment, "快照资源无法解析。", cancellationToken);
            return;
        }

        var schemas = await pluginSchemas.GetHttpSchemasAsync(release.DeploymentId, cancellationToken);
        var priorSecrets = await LoadPriorSecretsAsync(deployment, cancellationToken);
        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);

        var remote = await precheck.CheckAsync(
            deployment,
            desired.Select(x => new CompiledResource(
                    x.Kind,
                    x.ResourceId,
                    (JsonObject)x.Body,
                    x.Hash,
                    x.Secrets,
                    []))
                .ToList(),
            cancellationToken);

        if (!remote.Ok)
        {
            await BlockAsync(release, remote.Issues, remote.Warnings, cancellationToken);
            return;
        }

        deployment.TargetReleaseId = release.Id;
        deployment.UpdatedAt = clock.UtcNow;
        release.Validation = JsonSerializer.Serialize(new
        {
            blocking = Array.Empty<object>(),
            warnings = remote.Warnings,
            version = remote.Version,
            plugin_count = remote.PluginCount,
            scope = release.Scope,
        });

        await db.SaveChangesAsync(cancellationToken);

        if (!await leases.TryAcquireAsync(release.DeploymentId, executorId, cancellationToken))
        {
            await InconsistentAsync(release, deployment, "部署租约被其他发布或收敛任务占用。", cancellationToken);
            return;
        }

        using var heartbeatSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var heartbeat = HeartbeatAsync(release.Id, executorId, heartbeatSource.Token);

        try
        {
            var observed = await observedReader.ReadAsync(
                connection,
                release.DeploymentId,
                schemas,
                cancellationToken);

            if (release.Scope != ReleaseScopes.Full)
            {
                observed = FilterObserved(observed, release.Scope);
            }

            var apply = await applier.ApplyAsync(
                release,
                desired,
                observed,
                priorSecrets,
                connection,
                0,
                cancellationToken);

            if (!apply.Success)
            {
                await FailAndCompensateAsync(
                    release,
                    deployment,
                    apply.Executed,
                    connection,
                    schemas,
                    apply.NextSequence,
                    apply.Error ?? "apply 失败。",
                    cancellationToken);
                return;
            }

            var verify = await verification.VerifyAsync(
                release,
                desired,
                connection,
                schemas,
                apply.NextSequence,
                cancellationToken);

            if (!verify.Success)
            {
                await FailAndCompensateAsync(
                    release,
                    deployment,
                    apply.Executed,
                    connection,
                    schemas,
                    apply.NextSequence + desired.Count,
                    verify.Error ?? "读回验证失败。",
                    cancellationToken);
                return;
            }

            await applier.PersistObservedAsync(
                release.DeploymentId,
                desired,
                verify.LiveBodies,
                cancellationToken);

            if (release.Scope == ReleaseScopes.Full)
            {
                await policies.SwitchAsync(release.DeploymentId, snapshot.RoutePolicies, cancellationToken);
            }

            release.Status = ReleaseStatuses.Converged;
            release.FailureSummary = null;
            release.CompletedAt = clock.UtcNow;
            deployment.AppliedReleaseId = release.Id;
            deployment.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            await WriteAuditAsync("gateway.release.converged", release, cancellationToken);
        }
        finally
        {
            heartbeatSource.Cancel();

            try
            {
                await heartbeat;
            }
            catch (OperationCanceledException)
            {
                // 正常停机。
            }

            await leases.ReleaseAsync(release.DeploymentId, executorId, CancellationToken.None);
        }
    }

    private async Task FailAndCompensateAsync(
        GatewayRelease release,
        GatewayDeployment deployment,
        IReadOnlyList<ReleaseStep> executed,
        ApisixConnection connection,
        IReadOnlyDictionary<string, JsonObject> schemas,
        int sequenceStart,
        string error,
        CancellationToken cancellationToken)
    {
        var compensated = await compensation.CompensateAsync(
            release,
            executed,
            connection,
            schemas,
            sequenceStart,
            cancellationToken);

        release.FailureSummary = Truncate(error);
        release.CompletedAt = clock.UtcNow;

        if (compensated)
        {
            release.Status = ReleaseStatuses.RolledBack;
            deployment.TargetReleaseId = deployment.AppliedReleaseId;
            deployment.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync("gateway.release.rolled_back", release, cancellationToken);
            return;
        }

        release.Status = ReleaseStatuses.Inconsistent;
        deployment.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.inconsistent", release, cancellationToken);
    }

    private async Task BlockAsync(
        GatewayRelease release,
        IReadOnlyList<CompileIssue> issues,
        IReadOnlyList<string> warnings,
        CancellationToken cancellationToken)
    {
        release.Status = ReleaseStatuses.Blocked;
        release.FailureSummary = Truncate(issues.FirstOrDefault()?.Message ?? "远程预检未通过。");
        release.Validation = JsonSerializer.Serialize(new
        {
            blocking = issues.Select(x => new { code = x.Code, message = x.Message, kind = x.Kind, resourceId = x.ResourceId }),
            warnings,
        });
        release.CompletedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.blocked", release, cancellationToken);
    }

    private async Task InconsistentAsync(
        GatewayRelease release,
        GatewayDeployment deployment,
        string error,
        CancellationToken cancellationToken)
    {
        release.Status = ReleaseStatuses.Inconsistent;
        release.FailureSummary = Truncate(error);
        release.CompletedAt = clock.UtcNow;
        deployment.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.inconsistent", release, cancellationToken);
    }

    private async Task<List<DesiredResource>?> LoadDesiredAsync(
        ConfigSnapshot snapshot,
        string scope,
        CancellationToken cancellationToken)
    {
        var resources = await db.SnapshotResources
            .Where(x => x.SnapshotId == snapshot.Id)
            .ToListAsync(cancellationToken);

        var secrets = await db.SnapshotSecrets
            .Where(x => x.SnapshotId == snapshot.Id)
            .ToListAsync(cancellationToken);

        var secretsByResource = new Dictionary<string, List<CompiledSecret>>(StringComparer.Ordinal);

        foreach (var secret in secrets)
        {
            string value;

            try
            {
                value = protector.UnprotectPluginSecret(secret.Ciphertext);
            }
            catch (CryptographicException)
            {
                return null;
            }

            var key = $"{secret.Kind}:{secret.ResourceId}";

            if (!secretsByResource.TryGetValue(key, out var list))
            {
                list = [];
                secretsByResource[key] = list;
            }

            list.Add(new CompiledSecret(secret.Kind, secret.ResourceId, secret.FieldPath, value));
        }

        var result = new List<DesiredResource>();

        foreach (var resource in resources
                     .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                     .ThenBy(x => x.ResourceId, StringComparer.Ordinal))
        {
            if (scope == ReleaseScopes.Certificates && resource.Kind != SnapshotResourceKinds.Ssl)
            {
                continue;
            }

            if (scope == ReleaseScopes.Credentials && resource.Kind != SnapshotResourceKinds.Credential)
            {
                continue;
            }

            try
            {
                var body = JsonNode.Parse(resource.Body);

                if (body is null)
                {
                    return null;
                }

                result.Add(new DesiredResource(
                    resource.Kind,
                    resource.ResourceId,
                    body,
                    resource.Hash,
                    secretsByResource.GetValueOrDefault(
                        $"{resource.Kind}:{resource.ResourceId}") ?? []));
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return result;
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyList<CompiledSecret>>> LoadPriorSecretsAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyList<CompiledSecret>>(StringComparer.Ordinal);

        if (deployment.AppliedReleaseId is not { } releaseId)
        {
            return result;
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == releaseId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshotId is null)
        {
            return result;
        }

        var rows = await db.SnapshotSecrets
            .Where(x => x.SnapshotId == snapshotId)
            .ToListAsync(cancellationToken);

        foreach (var group in rows.GroupBy(x => $"{x.Kind}:{x.ResourceId}"))
        {
            var list = new List<CompiledSecret>();

            foreach (var row in group)
            {
                try
                {
                    list.Add(new CompiledSecret(
                        row.Kind,
                        row.ResourceId,
                        row.FieldPath,
                        protector.UnprotectPluginSecret(row.Ciphertext)));
                }
                catch (CryptographicException)
                {
                    logger.LogWarning(
                        "历史快照 {SnapshotId} 的密钥无法解密，补偿可能不完整。",
                        snapshotId);
                }
            }

            result[group.Key] = list;
        }

        return result;
    }

    private static Dictionary<string, ObservedState> FilterObserved(
        Dictionary<string, ObservedState> observed,
        string scope)
        => observed
            .Where(x => scope == ReleaseScopes.Certificates
                ? x.Value.Kind == SnapshotResourceKinds.Ssl
                : x.Value.Kind == SnapshotResourceKinds.Credential)
            .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);

    private async Task HeartbeatAsync(Guid releaseId, string executorId, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using var scope = scopeFactory.CreateScope();
                var heartbeatDb = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

                await heartbeatDb.GatewayReleases
                    .Where(x => x.Id == releaseId
                                && x.Status == ReleaseStatuses.Applying
                                && x.ExecutorId == executorId)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(x => x.HeartbeatAt, clock.UtcNow),
                        cancellationToken);

                await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // 执行结束或宿主停机。
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "发布 {ReleaseId} 心跳更新失败。", releaseId);
        }
    }

    private Task WriteAuditAsync(string action, GatewayRelease release, CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            release.CreatedBy,
            null,
            "gateway_release",
            release.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = release.DeploymentId,
                status = release.Status,
                version = release.Version,
                scope = release.Scope,
                failure = release.FailureSummary,
            }),
            null,
            cancellationToken);

    private static string Truncate(string value)
        => value.Length <= 1000 ? value : value[..1000];
}
