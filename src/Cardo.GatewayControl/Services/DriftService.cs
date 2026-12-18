using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 对账：期望值是该部署 target_release_id 对应快照，不是草稿。
/// 只对 applied_release_id == target_release_id 的部署生成漂移报告；
/// 默认只告警，人工 reconcile 才重新 apply。
/// </summary>
public sealed partial class DriftService(
    CardoDbContext db,
    DeploymentService deployments,
    IEnvironmentContext envContext,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    ApisixObservedReader observedReader,
    PluginPolicyService pluginPolicies,
    ClusterLeaseStore leases,
    AuditEventWriter audit,
    IClock clock,
    ILogger<DriftService> logger)
{
    public async Task<PagedResponse<DriftReportResponse>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        var convergence = await ConvergenceStateAsync(deploymentId, cancellationToken);
        var source = db.DriftReports.Where(x => x.DeploymentId == deploymentId);
        var total = await source.CountAsync(cancellationToken);
        var reports = await source
            .OrderByDescending(x => x.DetectedAt)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<DriftReportResponse>(
            reports.Select(x => ToResponse(x, convergence)).ToList(),
            total);
    }

    public async Task<DriftReportResponse> GetAsync(
        Guid deploymentId,
        Guid reportId,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        var report = await db.DriftReports
                         .FirstOrDefaultAsync(
                             x => x.Id == reportId && x.DeploymentId == deploymentId,
                             cancellationToken)
                     ?? throw BusinessErrorException.NotFound("漂移报告");

        var convergence = await ConvergenceStateAsync(deploymentId, cancellationToken);
        return ToResponse(report, convergence);
    }

    /// <summary>后台轮询：无可视结果，失败只记日志。漂移读写也持有部署租约，避免与人工检查并发。</summary>
    public async Task PollAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var owner = $"drift-poll:{Guid.CreateVersion7()}";

        if (!await leases.TryAcquireAsync(deploymentId, owner, cancellationToken))
        {
            return;
        }

        try
        {
            var outcome = await PollCoreAsync(deploymentId, cancellationToken);

            if (!outcome.Ok && outcome.Error is not null)
            {
                logger.LogWarning("部署 {DeploymentId} 漂移轮询跳过：{Error}", deploymentId, outcome.Error);
            }
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            logger.LogWarning(ex, "部署 {DeploymentId} 漂移轮询读取 APISIX 失败。", deploymentId);
        }
        finally
        {
            await leases.ReleaseAsync(deploymentId, owner, CancellationToken.None);
        }
    }

    /// <summary>人工立即检查：返回本轮结果；发布、收敛或其他漂移检查占用时抛 409。</summary>
    public async Task<DriftCheckResponse> CheckAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "deployment_busy",
                "该网关有进行中的发布，请等待完成后再检查漂移。");
        }

        var owner = $"drift-check:{Guid.CreateVersion7()}";

        if (!await leases.TryAcquireAsync(deploymentId, owner, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "deployment_busy",
                "该网关正在被发布、收敛或其他漂移检查占用，请稍后重试。");
        }

        try
        {
            // 人工检查没有外部超时，可能超过 90 秒租约；期间必须持续续约，
            // 否则后台轮询会认为租约已过期并并发进入同一部署。
            using var renewalCts = new CancellationTokenSource();
            var renewal = Task.Run(async () =>
            {
                while (!renewalCts.IsCancellationRequested)
                {
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(30), renewalCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }

                    if (!await leases.RenewAsync(deploymentId, owner, CancellationToken.None))
                    {
                        return;
                    }
                }
            }, CancellationToken.None);

            try
            {
                var outcome = await PollCoreAsync(deploymentId, cancellationToken);

                return new DriftCheckResponse(
                    clock.UtcNow,
                    outcome.Ok,
                    outcome.HasDrift,
                    outcome.Summary,
                    outcome.Error);
            }
            finally
            {
                renewalCts.Cancel();

                try
                {
                    await renewal;
                }
                catch (Exception)
                {
                    // 续约任务自身的异常不应掩盖检查结果。
                }
            }
        }
        finally
        {
            await leases.ReleaseAsync(deploymentId, owner, CancellationToken.None);
        }
    }
}
