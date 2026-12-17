using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

public sealed partial class AgentUpdateService
{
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

            await audit.WriteAsync(
                "server.agent_update_job.paused",
                null,
                "agent",
                "agent_update_job",
                target.JobId.ToString(),
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    jobId = target.JobId,
                    serverId,
                    stage = target.Job.Stage,
                    error = target.Error,
                }),
                null,
                cancellationToken,
                actorType: "system",
                result: "failure");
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
        var serverState = await db.Servers
            .AsNoTracking()
            .Where(x => x.Id == target.ServerId && x.DeletedAt == null)
            .Select(x => new { x.Status, x.ReadOnly })
            .FirstOrDefaultAsync(cancellationToken);
        if (serverState is null
            || serverState.Status != ServerStatuses.Active
            || serverState.ReadOnly)
        {
            target.Status = AgentUpdateTargetStatuses.Skipped;
            target.Error = "节点已停用或只读，已跳过代理更新。";
            target.CompletedAt = clock.UtcNow;
            target.UpdatedAt = clock.UtcNow;
            job.UpdatedAt = clock.UtcNow;
            return false;
        }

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
            .Where(x => x.DeletedAt == null
                        && x.Status == ServerStatuses.Active
                        && !x.ReadOnly);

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
