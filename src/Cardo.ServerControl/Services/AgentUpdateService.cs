using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>Agent 自更新任务：目标展开、三阶段灰度、结果回写与版本矩阵。</summary>
public sealed partial class AgentUpdateService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AgentReleaseService releases,
    AgentUpdateTokenService tokens,
    PlatformSettingsStore settingsStore,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<AgentUpdateJobListResponse> ListAsync(
        int? limit,
        string? cursor,
        CancellationToken cancellationToken)
    {
        var take = ServerPaging.Normalize(limit);
        var position = ServerCursor.ParseOrThrow(cursor);

        IQueryable<AgentUpdateJob> query = position is { } p
            ? db.AgentUpdateJobs
                .FromSqlInterpolated($"""
                    SELECT * FROM server.agent_update_jobs
                    WHERE (created_at, id) < ({p.Timestamp}, {p.Id})
                    """)
                .AsNoTracking()
            : db.AgentUpdateJobs.AsNoTracking();

        var jobs = await query
            .Include(x => x.Release)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(take + 1)
            .ToListAsync(cancellationToken);

        var nextCursor = ServerPaging.NextCursor(jobs, take, x => x.CreatedAt, x => x.Id);
        if (jobs.Count > take)
        {
            jobs.RemoveAt(take);
        }

        return new AgentUpdateJobListResponse(
            await ToResponsesAsync(jobs, cancellationToken),
            nextCursor);
    }

    public async Task<AgentUpdateJobResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await db.AgentUpdateJobs
                      .AsNoTracking()
                      .Include(x => x.Release)
                      .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("Agent 更新任务");

        var responses = await ToResponsesAsync([job], cancellationToken);
        return responses[0];
    }

    /// <summary>恢复已暂停的灰度：当前批次失败目标重置为待推送，并重新开始等待窗口。</summary>
    public async Task<AgentUpdateJobResponse> ResumeAsync(
        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var job = await db.AgentUpdateJobs
                      .Include(x => x.Targets)
                      .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("Agent 更新任务");

        if (job.Status != AgentUpdateJobStatuses.Paused)
        {
            throw BusinessErrorException.Conflict("invalid_transition", "只有已暂停的任务可以恢复。");
        }

        var now = clock.UtcNow;
        var reset = 0;

        foreach (var target in job.Targets.Where(x =>
                     x.Stage == job.Stage && x.Status == AgentUpdateTargetStatuses.Failed))
        {
            target.Status = AgentUpdateTargetStatuses.Pending;
            target.Error = null;
            target.StartedAt = null;
            target.CompletedAt = null;
            target.UpdatedAt = now;
            reset++;
        }

        job.Status = AgentUpdateJobStatuses.Running;
        job.StageStartedAt = now;
        job.UpdatedAt = now;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.agent_update_job.resumed",
                actor.Id,
                actor.Name,
                "agent_update_job",
                job.Id.ToString(),
                JsonSerializer.Serialize(new { stage = job.Stage, reset }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        return await GetAsync(id, cancellationToken);
    }

    public async Task<AgentUpdateJobResponse> CreateAsync(
        AgentUpdateJobRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var release = await releases.GetAsync(request.ReleaseId, cancellationToken);
        var servers = await ExpandTargetsAsync(request, cancellationToken);
        if (servers.Count == 0)
        {
            throw BusinessErrorException.Invalid("no_targets", "目标筛选没有匹配到任何服务器。");
        }

        var ordered = servers.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var total = ordered.Count;
        var stage1 = 1;
        var stage2 = total > 1 ? Math.Max(1, (int)Math.Ceiling(total * 0.1)) : 0;

        var now = clock.UtcNow;
        var job = new AgentUpdateJob
        {
            Id = Guid.CreateVersion7(),
            ReleaseId = release.Id,
            ScopeMode = string.IsNullOrWhiteSpace(request.ScopeMode)
                ? "all"
                : request.ScopeMode.Trim().ToLowerInvariant(),
            ScopeValue = string.IsNullOrWhiteSpace(request.ScopeValue) ? null : request.ScopeValue.Trim(),
            Status = AgentUpdateJobStatuses.Running,
            Stage = 1,
            StageStartedAt = now,
            CreatedByUserId = actor.Id,
            CreatedByName = ServerCommandSupport.Trim(actor.Name, 128),
            CreatedAt = now,
            UpdatedAt = now,
        };

        for (var index = 0; index < total; index++)
        {
            var stage = index < stage1 ? 1 : index < stage1 + stage2 ? 2 : 3;
            job.Targets.Add(new AgentUpdateTarget
            {
                Id = Guid.CreateVersion7(),
                JobId = job.Id,
                ServerId = ordered[index].Id,
                Stage = stage,
                Status = AgentUpdateTargetStatuses.Pending,
                UpdatedAt = now,
            });
        }

        db.AgentUpdateJobs.Add(job);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.agent_update_job.created",
                actor.Id,
                actor.Name,
                "agent_update_job",
                job.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    release.Version,
                    release.Platform,
                    release.Arch,
                    job.ScopeMode,
                    targets = total,
                }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        return await GetAsync(job.Id, cancellationToken);
    }

}
