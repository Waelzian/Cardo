using System.Text.Json;
using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Services;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// ACME 证书绑定推送重试：证书已签发但绑定仍为 pending/failed/blocked 时，
/// 每 2 分钟重新生成证书系统发布；对失败的移除系统发布也会基于当前已生效快照重试清理。
/// </summary>
public sealed class CertificateBindingSyncRetryService(
    IServiceScopeFactory scopeFactory,
    ILogger<CertificateBindingSyncRetryService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RetryAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "证书绑定系统发布重试失败。");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RetryAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var certificates = scope.ServiceProvider.GetRequiredService<ICertificateQuery>();
        var push = scope.ServiceProvider.GetRequiredService<GatewayCertificatePushService>();
        var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        await RetryBindingsAsync(db, certificates, push, audit, clock, cancellationToken);
        await RetryRemovalsAsync(db, push, cancellationToken);
    }

    private async Task RetryBindingsAsync(
        CardoDbContext db,
        ICertificateQuery certificates,
        GatewayCertificatePushService push,
        AuditEventWriter audit,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var bindings = await db.GatewayCertificateBindings
            .Include(x => x.Deployment)
            .Where(x => x.SyncReleaseId == null
                        && (x.Status == CertificateBindingStatuses.Failed
                            || x.Status == CertificateBindingStatuses.Blocked
                            || (x.Status == CertificateBindingStatuses.Pending && x.MaterialVersion > 0))
                        && x.Deployment != null
                        && x.Deployment.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (bindings.Count == 0)
        {
            return;
        }

        var descriptors = await certificates.FindManyAsync(
            bindings.Select(x => x.CertificateId).Distinct().ToList(),
            cancellationToken);

        foreach (var binding in bindings)
        {
            if (!descriptors.TryGetValue(binding.CertificateId, out var certificate)
                || certificate.Source != CertificateSources.Acme)
            {
                continue;
            }

            if (binding.Deployment!.CertificatePushEnabled is false)
            {
                if (binding.Status != CertificateBindingStatuses.Blocked)
                {
                    binding.Status = CertificateBindingStatuses.Blocked;
                    binding.LastError = "该网关未开启证书推送；ACME 证书绑定不会下发。";
                    binding.UpdatedAt = clock.UtcNow;
                    await db.SaveChangesAsync(cancellationToken);
                }

                continue;
            }

            if (certificate.Status is not (CertificateStatuses.Issued or CertificateStatuses.Expiring))
            {
                continue;
            }

            try
            {
                await push.PushAsync(binding.Id, cancellationToken);

                await audit.WriteAsync(
                    "gateway.certificate_binding.sync_retried",
                    null,
                    "system",
                    "gateway_certificate_binding",
                    binding.Id.ToString(),
                    null,
                    null,
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                binding.Status = CertificateBindingStatuses.Failed;
                binding.LastError = ex.Message.Length <= 1000 ? ex.Message : ex.Message[..1000];
                binding.UpdatedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);

                logger.LogWarning(
                    ex,
                    "证书绑定 {BindingId} 系统发布重试仍失败。",
                    binding.Id);
            }
        }
    }

    private async Task RetryRemovalsAsync(
        CardoDbContext db,
        GatewayCertificatePushService push,
        CancellationToken cancellationToken)
    {
        var failedRemovals = await db.GatewayReleases
            .AsNoTracking()
            .Where(x => x.Source == SnapshotSources.Acme
                        && x.Scope == ReleaseScopes.Certificates
                        && (x.Status == ReleaseStatuses.Blocked
                            || x.Status == ReleaseStatuses.Inconsistent
                            || x.Status == ReleaseStatuses.RolledBack
                            || x.Status == ReleaseStatuses.Cancelled))
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.DeploymentId, x.Diff })
            .ToListAsync(cancellationToken);

        var seen = new HashSet<(Guid DeploymentId, Guid ResourceId)>();

        foreach (var release in failedRemovals)
        {
            var resourceId = ReadRemovedSslId(release.Diff);

            if (resourceId is null || !seen.Add((release.DeploymentId, resourceId.Value)))
            {
                continue;
            }

            try
            {
                await push.RetryRemovalAsync(release.DeploymentId, resourceId.Value, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    ex,
                    "重试移除部署 {DeploymentId} 的 SSL 资源 {ResourceId} 失败。",
                    release.DeploymentId,
                    resourceId);
            }
        }
    }

    private static Guid? ReadRemovedSslId(string diff)
    {
        try
        {
            using var document = JsonDocument.Parse(diff);

            if (document.RootElement.TryGetProperty("items", out var items)
                && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    if (item.TryGetProperty("action", out var action)
                        && action.ValueKind == JsonValueKind.String
                        && action.GetString() == "removed"
                        && item.TryGetProperty("id", out var id)
                        && Guid.TryParse(id.GetString(), out var parsed))
                    {
                        return parsed;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // 旧/损坏 diff 跳过。
        }

        return null;
    }
}
