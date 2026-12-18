using System.Net.Sockets;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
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
public sealed partial class DeploymentHealthService(
    IServiceScopeFactory scopeFactory,
    GatewayAgentSessionHub sessionHub,
    GatewayAgentRelay relay,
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
                .Include(x => x.Instances.Where(i => i.DeletedAt == null))
                .ThenInclude(i => i.Agent)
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

                        var onlineAgentId = instance.Agent is { RevokedAt: null } agent
                                            && sessionHub.IsOnline(agent.Id)
                            ? agent.Id
                            : (Guid?)null;

                        var admin = instance.Endpoints.FirstOrDefault(x =>
                            x.Role == GatewayEndpointRoles.Admin && x.Enabled);

                        if (admin is null && onlineAgentId is null)
                        {
                            results.Add(new InstanceProbeResult(
                                instance.Id,
                                DeploymentHealthStatuses.Unreachable,
                                "admin_endpoint_missing",
                                "admin_endpoint_missing",
                                instance.ApisixVersion));
                            continue;
                        }

                        var url = onlineAgentId is { } relayId
                            ? GatewayAgentRelayUri.Build(relayId)
                            : GatewayEndpointUrl.Build(
                                admin!.Scheme,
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
                        var probeError = probe.Reachable ? null : probe.Error;

                        if (status == DeploymentHealthStatuses.Healthy)
                        {
                            var dataPlaneError = await ProbeDataPlaneAsync(instance, onlineAgentId, timeout.Token);
                            if (dataPlaneError is not null)
                            {
                                status = DeploymentHealthStatuses.Degraded;
                                probeError = dataPlaneError;
                            }
                        }

                        results.Add(new InstanceProbeResult(
                            instance.Id,
                            status,
                            probeError,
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
                    logger.LogWarning("部署 {DeploymentId} 健康探测超时，标记为 unknown。", deployment.Id);
                    await MarkUnknownAsync(db, deployment, "probe_timeout");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // 单个部署的凭据解密/数据库异常不能中止整轮探测；不保留旧 healthy。
                    logger.LogWarning(ex, "部署 {DeploymentId} 健康探测失败，标记为 unknown。", deployment.Id);
                    await MarkUnknownAsync(db, deployment, "probe_failed");
                }
            });
    }

}
