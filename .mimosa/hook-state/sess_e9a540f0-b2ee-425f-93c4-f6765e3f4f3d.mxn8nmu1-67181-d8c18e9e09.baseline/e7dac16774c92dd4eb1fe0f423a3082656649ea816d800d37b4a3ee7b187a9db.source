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
public sealed class AgentUpdateService(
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

        return await GetAsync(job.Id, cancellationToken);
    }

    /// <summary>代理确认更新包已落地并即将重启；失败立即终止当前批次。</summary>
    public async Task HandleResultAsync(
        Guid serverId,
        string releaseId,
        bool success,
        string? error,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(releaseId, out var releaseGuid))
        {
            return;
        }

        var target = await db.AgentUpdateTargets
            .Include(x => x.Job)
            .Where(x => x.ServerId == serverId
                        && x.Status == AgentUpdateTargetStatuses.Running
                        && x.Job != null
                        && x.Job.Status == AgentUpdateJobStatuses.Running
                        && x.Job.ReleaseId == releaseGuid)
            .FirstOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return;
        }

        if (!success)
        {
            target.Status = AgentUpdateTargetStatuses.Failed;
            target.Error = ServerCommandSupport.Trim(error, 512) ?? "代理拒绝更新。";
            target.CompletedAt = clock.UtcNow;
            target.UpdatedAt = clock.UtcNow;
            target.Job!.Status = AgentUpdateJobStatuses.Paused;
            target.Job.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>代理重连版本已达到目标版本时确认成功。</summary>
    public async Task HandleHelloAsync(
        Guid serverId,
        string agentVersion,
        CancellationToken cancellationToken)
    {
        var targets = await db.AgentUpdateTargets
            .Include(x => x.Job)
            .ThenInclude(x => x!.Release)
            .Where(x => x.ServerId == serverId
                        && x.Status == AgentUpdateTargetStatuses.Running
                        && x.Job != null
                        && x.Job.Status == AgentUpdateJobStatuses.Running)
            .ToListAsync(cancellationToken);

        foreach (var target in targets.Where(x =>
                     string.Equals(x.Job!.Release?.Version, agentVersion, StringComparison.Ordinal)))
        {
            target.Status = AgentUpdateTargetStatuses.Succeeded;
            target.Error = null;
            target.CompletedAt = clock.UtcNow;
            target.UpdatedAt = clock.UtcNow;
        }

        if (targets.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    internal async Task<bool> DispatchAsync(
        AgentUpdateJob job,
        AgentRelease release,
        AgentUpdateTarget target,
        CancellationToken cancellationToken)
    {
        var peer = hub.GetPeer(target.ServerId);
        if (peer is null)
        {
            return false;
        }

        if (!string.Equals(peer.Os, release.Platform, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(peer.Arch, release.Arch, StringComparison.OrdinalIgnoreCase))
        {
            // 平台不匹配是可预见的跳过项，不应暂停整批灰度。
            target.Status = AgentUpdateTargetStatuses.Skipped;
            target.Error = $"平台不匹配：代理为 {peer.Os}/{peer.Arch}，已跳过。";
            target.CompletedAt = clock.UtcNow;
            target.UpdatedAt = clock.UtcNow;
            job.UpdatedAt = clock.UtcNow;
            return false;
        }

        if (string.Equals(peer.AgentVersion, release.Version, StringComparison.Ordinal))
        {
            // 版本相同时无法用重连 Hello 证明更新已生效；直接记为已是目标版本，避免虚假成功。
            target.Status = AgentUpdateTargetStatuses.Succeeded;
            target.Error = "代理已是目标版本，未重复更新。";
            target.CompletedAt = clock.UtcNow;
            target.UpdatedAt = clock.UtcNow;
            job.UpdatedAt = clock.UtcNow;
            return false;
        }

        var snapshot = await settingsStore.GetAsync(cancellationToken);
        var baseUrl = (snapshot.PublicBaseUrl ?? string.Empty).Trim().TrimEnd('/');

        if (baseUrl.Length == 0)
        {
            // localhost 对远程节点不可达，下载必然失败；提前拒绝并提示管理员配置。
            throw BusinessErrorException.Conflict(
                "public_base_url_missing",
                "平台公网访问地址未配置，无法生成代理更新下载链接；请先在平台设置中配置公网访问地址。");
        }

        var token = tokens.Create(release.Id, out _);
        var manifest = AgentReleaseManifest.Build(
            release.Version,
            release.Platform,
            release.Arch,
            release.Sha256,
            release.SizeBytes);

        // 令牌只随 gRPC 消息下发、由代理放进请求头；下载地址本身保持干净。
        await hub.SendAsync(target.ServerId, new ServerMessage
        {
            AgentUpdate = new AgentUpdate
            {
                ReleaseId = release.Id.ToString("N"),
                Version = release.Version,
                Platform = release.Platform,
                Arch = release.Arch,
                Sha256 = release.Sha256,
                Size = release.SizeBytes,
                DownloadUrl = $"{baseUrl}/server-agent/updates/{release.Id:N}",
                DownloadToken = token,
                Signature = release.Signature,
                Manifest = manifest,
            },
        }, cancellationToken);

        target.Status = AgentUpdateTargetStatuses.Running;
        target.StartedAt = clock.UtcNow;
        target.Error = null;
        target.UpdatedAt = clock.UtcNow;
        job.UpdatedAt = clock.UtcNow;
        return true;
    }

    private async Task<List<ServerNode>> ExpandTargetsAsync(
        AgentUpdateJobRequest request,
        CancellationToken cancellationToken)
    {
        IQueryable<ServerNode> query = db.Servers
            .AsNoTracking()
            .Where(x => x.DeletedAt == null && x.Status == ServerStatuses.Active);

        switch ((request.ScopeMode ?? "all").Trim().ToLowerInvariant())
        {
            case "all":
                return await query.OrderBy(x => x.Name).ToListAsync(cancellationToken);

            case "tag":
                var tag = (request.ScopeValue ?? string.Empty).Trim();
                if (tag.Length is 0 or > 64)
                {
                    throw BusinessErrorException.InvalidField("invalid_scope", "scopeValue", "标签需为 1 到 64 个字符。");
                }

                var all = await query.ToListAsync(cancellationToken);
                return all
                    .Where(x => ServerCommandSupport.ReadList(x.Tags).Contains(tag, StringComparer.Ordinal))
                    .OrderBy(x => x.Name)
                    .ToList();

            case "servers":
                var ids = (request.ServerIds ?? []).Distinct().ToList();
                if (ids.Count == 0)
                {
                    throw BusinessErrorException.Invalid("no_targets", "请选择至少一台服务器。");
                }

                return await query
                    .Where(x => ids.Contains(x.Id))
                    .OrderBy(x => x.Name)
                    .ToListAsync(cancellationToken);

            default:
                throw BusinessErrorException.InvalidField("invalid_scope", "scopeMode", "作用范围只能是 all、tag 或 servers。");
        }
    }

    private async Task<List<AgentUpdateJobResponse>> ToResponsesAsync(
        IReadOnlyList<AgentUpdateJob> jobs,
        CancellationToken cancellationToken)
    {
        if (jobs.Count == 0)
        {
            return [];
        }

        var jobIds = jobs.Select(x => x.Id).ToList();
        var targets = await db.AgentUpdateTargets
            .AsNoTracking()
            .Where(x => jobIds.Contains(x.JobId))
            .OrderBy(x => x.Stage)
            .ThenBy(x => x.StartedAt)
            .ToListAsync(cancellationToken);

        var serverIds = targets.Select(x => x.ServerId).Distinct().ToList();
        var names = await db.Servers
            .AsNoTracking()
            .Where(x => serverIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var byJob = targets
            .GroupBy(x => x.JobId)
            .ToDictionary(x => x.Key, x => x.ToList());

        return jobs
            .Select(job => ToResponse(job, byJob.GetValueOrDefault(job.Id) ?? [], names))
            .ToList();
    }

    private static AgentUpdateJobResponse ToResponse(
        AgentUpdateJob job,
        IReadOnlyList<AgentUpdateTarget> targets,
        IReadOnlyDictionary<Guid, string> names)
        => new(
            job.Id,
            job.ReleaseId,
            job.Release?.Version ?? string.Empty,
            job.Release?.Platform ?? string.Empty,
            job.Release?.Arch ?? string.Empty,
            job.ScopeMode,
            job.ScopeValue,
            job.Status,
            job.Stage,
            job.CreatedByName,
            job.CreatedAt,
            targets.Select(target => new AgentUpdateTargetResponse(
                target.ServerId,
                names.GetValueOrDefault(target.ServerId, "—"),
                target.Stage,
                target.Status,
                target.Error,
                target.StartedAt,
                target.CompletedAt)).ToList());
}
