using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 每 30 秒按实例探测 Admin API，记录实例健康并聚合部署健康。
/// 不可达/未授权不阻止查看配置，但发布与 reconcile 的预检会阻断。
/// </summary>
public sealed class DeploymentHealthService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<DeploymentHealthService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PerDeploymentTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RoundBudget = TimeSpan.FromSeconds(90);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProbeAllAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "部署健康探测失败。");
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

    private async Task ProbeAllAsync(CancellationToken cancellationToken)
    {
        List<GatewayDeployment> deployments;

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            deployments = await db.GatewayDeployments
                .AsNoTracking()
                .Include(x => x.Instances.Where(i => i.DeletedAt == null))
                .ThenInclude(i => i.Endpoints.Where(e => e.DeletedAt == null))
                .Where(x => x.DeletedAt == null)
                .ToListAsync(cancellationToken);
        }

        // 有界并发 + 单部署超时：一个不可达部署不再拖长整轮探测。
        using var round = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        round.CancelAfter(RoundBudget);

        await Parallel.ForEachAsync(
            deployments,
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = round.Token },
            async (deployment, token) =>
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
                var credentials = scope.ServiceProvider.GetRequiredService<DeploymentCredentialStore>();
                var apisix = scope.ServiceProvider.GetRequiredService<IGatewayDataPlane>();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(PerDeploymentTimeout);

                try
                {
                    var keys = await credentials.FindAsync(deployment.Id, timeout.Token);

                    if (keys is null)
                    {
                        await MarkAllAsync(
                            db,
                            deployment,
                            DeploymentHealthStatuses.Unauthorized,
                            "凭据缺失或无法解密。",
                            timeout.Token);
                        return;
                    }

                    if (deployment.Instances.Count == 0)
                    {
                        await ProbeLegacyDeploymentAsync(
                            db,
                            apisix,
                            deployment,
                            keys,
                            timeout.Token);
                        return;
                    }

                    var results = new List<InstanceProbeResult>(deployment.Instances.Count);

                    foreach (var instance in deployment.Instances.OrderBy(x => x.CreatedAt))
                    {
                        if (!instance.Enabled)
                        {
                            continue;
                        }

                        var admin = instance.Endpoints.FirstOrDefault(x =>
                            x.Role == GatewayEndpointRoles.Admin && x.Enabled);

                        if (admin is null)
                        {
                            results.Add(new InstanceProbeResult(
                                instance.Id,
                                DeploymentHealthStatuses.Unreachable,
                                "admin_endpoint_missing",
                                "admin_endpoint_missing",
                                instance.ApisixVersion));
                            continue;
                        }

                        var url = GatewayEndpointUrl.Build(
                            admin.Scheme,
                            admin.Host,
                            admin.Port,
                            admin.Path);

                        var connection = new ApisixConnection(url, keys.AdminKey, keys.ViewerKey);
                        var probe = await apisix.ProbeAsync(connection, DataPlaneKey.Viewer, timeout.Token);
                        var status = probe.Reachable
                            ? DeploymentHealthStatuses.Healthy
                            : probe.ErrorKind == ApisixProbeErrorKind.Unauthorized
                                ? DeploymentHealthStatuses.Unauthorized
                                : DeploymentHealthStatuses.Unreachable;

                        results.Add(new InstanceProbeResult(
                            instance.Id,
                            status,
                            probe.Reachable ? null : probe.Error,
                            null,
                            string.IsNullOrWhiteSpace(probe.Version) ? instance.ApisixVersion : probe.Version,
                            (int)Math.Min(probe.LatencyMs, int.MaxValue)));
                    }

                    foreach (var result in results)
                    {
                        await UpdateInstanceHealthAsync(db, result, timeout.Token);
                    }

                    var aggregate = InstanceHealthAggregator.Aggregate(results);
                    var latency = results
                        .Where(x => x.LatencyMs is not null)
                        .Select(x => x.LatencyMs)
                        .Max();
                    var error = results
                        .FirstOrDefault(x => x.Status != DeploymentHealthStatuses.Healthy)?.Error;
                    var version = results
                        .Select(x => x.Version)
                        .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                        ?? deployment.ApisixVersion;

                    await UpdateDeploymentHealthAsync(
                        db,
                        deployment.Id,
                        aggregate,
                        latency,
                        error,
                        version,
                        timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning("部署 {DeploymentId} 健康探测超时，本轮跳过。", deployment.Id);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // 单个部署的凭据解密/数据库异常不能中止整轮探测。
                    logger.LogWarning(ex, "部署 {DeploymentId} 健康探测失败，本轮跳过。", deployment.Id);
                }
            });
    }

    private async Task ProbeLegacyDeploymentAsync(
        CardoDbContext db,
        IGatewayDataPlane apisix,
        GatewayDeployment deployment,
        DeploymentKeys keys,
        CancellationToken cancellationToken)
    {
        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
        var probe = await apisix.ProbeAsync(connection, DataPlaneKey.Viewer, cancellationToken);
        var status = probe.Reachable
            ? DeploymentHealthStatuses.Healthy
            : probe.ErrorKind == ApisixProbeErrorKind.Unauthorized
                ? DeploymentHealthStatuses.Unauthorized
                : DeploymentHealthStatuses.Unreachable;

        await UpdateDeploymentHealthAsync(
            db,
            deployment.Id,
            status,
            (int)Math.Min(probe.LatencyMs, int.MaxValue),
            probe.Reachable ? null : probe.Error,
            string.IsNullOrWhiteSpace(probe.Version) ? deployment.ApisixVersion : probe.Version,
            cancellationToken);
    }

    private async Task MarkAllAsync(
        CardoDbContext db,
        GatewayDeployment deployment,
        string status,
        string error,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        await db.GatewayInstances
            .Where(x => x.DeploymentId == deployment.Id
                        && x.DeletedAt == null
                        && x.Enabled)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, status)
                    .SetProperty(x => x.LastHealthError, error)
                    .SetProperty(x => x.LastHealthAt, now),
                cancellationToken);

        await UpdateDeploymentHealthAsync(
            db,
            deployment.Id,
            status,
            null,
            error,
            deployment.ApisixVersion,
            cancellationToken);
    }

    private async Task UpdateInstanceHealthAsync(
        CardoDbContext db,
        InstanceProbeResult result,
        CancellationToken cancellationToken)
        => await db.GatewayInstances
            .Where(x => x.Id == result.InstanceId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, result.Status)
                    .SetProperty(x => x.LastHealthLatencyMs, result.LatencyMs)
                    .SetProperty(x => x.LastHealthError, result.Error)
                    .SetProperty(x => x.LastHealthAt, clock.UtcNow)
                    .SetProperty(x => x.ApisixVersion, result.Version),
                cancellationToken);

    private async Task UpdateDeploymentHealthAsync(
        CardoDbContext db,
        Guid deploymentId,
        string status,
        int? latencyMs,
        string? error,
        string? version,
        CancellationToken cancellationToken)
        => await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, status)
                    .SetProperty(x => x.LastHealthLatencyMs, latencyMs)
                    .SetProperty(x => x.LastHealthError, error)
                    .SetProperty(x => x.LastHealthAt, clock.UtcNow)
                    .SetProperty(x => x.ApisixVersion, version),
                cancellationToken);
}
