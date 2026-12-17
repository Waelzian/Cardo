using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 灰度更新协调器：阶段 1 一台 → 阶段 2 约 10% → 阶段 3 全量。
/// 当前阶段出现失败立即暂停；全部成功才推进下一阶段。
/// </summary>
public sealed class AgentUpdateCoordinator(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<AgentUpdateCoordinator> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TargetTimeout = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                await AdvanceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Agent 更新灰度推进失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task AdvanceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var updates = scope.ServiceProvider.GetRequiredService<AgentUpdateService>();
        var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();

        var jobs = await db.AgentUpdateJobs
            .Include(x => x.Release)
            .Include(x => x.Targets)
            .Where(x => x.Status == AgentUpdateJobStatuses.Running)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;

        foreach (var job in jobs)
        {
            if (job.Release is null)
            {
                continue;
            }

            var current = job.Targets.Where(x => x.Stage == job.Stage).ToList();
            if (current.Count == 0)
            {
                job.Status = AgentUpdateJobStatuses.Completed;
                job.UpdatedAt = now;
                continue;
            }

            foreach (var target in current.Where(x => x.Status == AgentUpdateTargetStatuses.Running))
            {
                if (target.StartedAt is { } started && now - started > TargetTimeout)
                {
                    target.Status = AgentUpdateTargetStatuses.Failed;
                    target.Error = "更新超时，未收到新版本连接。";
                    target.CompletedAt = now;
                    target.UpdatedAt = now;
                }
            }

            foreach (var target in current.Where(x => x.Status == AgentUpdateTargetStatuses.Pending))
            {
                if (now - job.StageStartedAt > TargetTimeout)
                {
                    target.Status = AgentUpdateTargetStatuses.Failed;
                    target.Error = "等待代理上线超时。";
                    target.CompletedAt = now;
                    target.UpdatedAt = now;
                    continue;
                }

                try
                {
                    await updates.DispatchAsync(job, job.Release, target, cancellationToken);
                }
                catch (BusinessErrorException ex)
                {
                    // 基址未配置等可预期错误：把目标记为失败并暂停本任务，避免每 10 秒重复报错。
                    target.Status = AgentUpdateTargetStatuses.Failed;
                    target.Error = ex.Message;
                    target.CompletedAt = now;
                    target.UpdatedAt = now;
                    logger.LogWarning("代理更新任务 {JobId} 无法下发：{Message}", job.Id, ex.Message);
                }

                await db.SaveChangesAsync(cancellationToken);
            }

            if (current.Any(x => x.Status == AgentUpdateTargetStatuses.Failed))
            {
                job.Status = AgentUpdateJobStatuses.Paused;
                job.UpdatedAt = now;
                await db.SaveChangesAsync(cancellationToken);

                await audit.WriteAsync(
                    "server.agent_update_job.paused",
                    null,
                    "update-coordinator",
                    "agent_update_job",
                    job.Id.ToString(),
                    $$"""{"stage":{{job.Stage}}}""",
                    null,
                    cancellationToken,
                    actorType: "system",
                    result: "failure");

                continue;
            }

            if (current.All(x =>
                    x.Status == AgentUpdateTargetStatuses.Succeeded
                    || x.Status == AgentUpdateTargetStatuses.Skipped))
            {
                if (job.Targets.Any(x => x.Stage > job.Stage))
                {
                    job.Stage += 1;
                    job.StageStartedAt = now;
                    job.UpdatedAt = now;
                    continue;
                }

                job.Status = AgentUpdateJobStatuses.Completed;
                job.UpdatedAt = now;

                await audit.WriteAsync(
                    "server.agent_update_job.completed",
                    null,
                    "update-coordinator",
                    "agent_update_job",
                    job.Id.ToString(),
                    $$"""{"stage":{{job.Stage}}}""",
                    null,
                    cancellationToken,
                    actorType: "system");
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
