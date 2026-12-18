using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>物理节点对项目环境的部署授权、沙箱边界与资源配额管理。</summary>
public sealed class NodeGrantService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<NodeGrantResponse>> ListAsync(
        Guid nodeId,
        CancellationToken cancellationToken)
    {
        if (!await db.Servers.AnyAsync(x => x.Id == nodeId, cancellationToken))
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        var grants = await db.NodeEnvironmentGrants
            .AsNoTracking()
            .Include(x => x.Environment)
            .ThenInclude(x => x!.Project)
            .Where(x => x.NodeId == nodeId)
            .OrderBy(x => x.Environment!.Project!.Slug)
            .ThenBy(x => x.Environment!.Slug)
            .ToListAsync(cancellationToken);

        return grants.Select(ToResponse).ToList();
    }

    public async Task<NodeGrantResponse> UpsertAsync(
        Guid nodeId,
        Guid environmentId,
        UpsertNodeGrantRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (!await db.Servers.AnyAsync(x => x.Id == nodeId, cancellationToken))
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        var env = await db.Environments
            .Include(x => x.Project)
            .FirstOrDefaultAsync(x => x.Id == environmentId, cancellationToken)
            ?? throw BusinessErrorException.NotFound("环境");

        ValidateQuotas(request);
        var bindPaths = NormalizeBindPaths(request.AllowedBindPaths);
        var now = clock.UtcNow;

        var grant = await db.NodeEnvironmentGrants
            .FirstOrDefaultAsync(
                x => x.NodeId == nodeId && x.EnvironmentId == environmentId,
                cancellationToken);

        if (grant is null)
        {
            grant = new NodeEnvironmentGrant
            {
                Id = Guid.CreateVersion7(),
                NodeId = nodeId,
                EnvironmentId = environmentId,
                AllowHostNetwork = request.AllowHostNetwork,
                AllowProcessApps = request.AllowProcessApps,
                AllowedBindPaths = bindPaths,
                MaxDeployments = request.MaxDeployments,
                MaxCpuCores = request.MaxCpuCores,
                MaxMemoryBytes = request.MaxMemoryBytes,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                CreatedByUserId = actor.Id,
                Environment = env,
            };
            db.NodeEnvironmentGrants.Add(grant);
        }
        else
        {
            grant.AllowHostNetwork = request.AllowHostNetwork;
            grant.AllowProcessApps = request.AllowProcessApps;
            grant.AllowedBindPaths = bindPaths;
            grant.MaxDeployments = request.MaxDeployments;
            grant.MaxCpuCores = request.MaxCpuCores;
            grant.MaxMemoryBytes = request.MaxMemoryBytes;
            grant.UpdatedAtUtc = now;
            grant.Environment = env;
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.grant.upserted",
            actor.Id,
            actor.Name,
            "server_node",
            nodeId.ToString(),
            JsonSerializer.Serialize(new
            {
                environment_id = environmentId,
                allow_host_network = grant.AllowHostNetwork,
                allow_process_apps = grant.AllowProcessApps,
                allowed_bind_paths = grant.AllowedBindPaths,
                max_deployments = grant.MaxDeployments,
                max_cpu_cores = grant.MaxCpuCores,
                max_memory_bytes = grant.MaxMemoryBytes,
            }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(grant);
    }

    public async Task DeleteAsync(
        Guid nodeId,
        Guid environmentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var grant = await db.NodeEnvironmentGrants
            .FirstOrDefaultAsync(
                x => x.NodeId == nodeId && x.EnvironmentId == environmentId,
                cancellationToken)
            ?? throw BusinessErrorException.NotFound("节点环境授权");

        db.NodeEnvironmentGrants.Remove(grant);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.grant.deleted",
            actor.Id,
            actor.Name,
            "server_node",
            nodeId.ToString(),
            JsonSerializer.Serialize(new { environment_id = environmentId }),
            actor.IpAddress,
            cancellationToken);
    }

    public void AddDefaultGrant(Guid nodeId, Guid? actorId, DateTimeOffset now)
    {
        db.NodeEnvironmentGrants.Add(new NodeEnvironmentGrant
        {
            Id = Guid.CreateVersion7(),
            NodeId = nodeId,
            EnvironmentId = WorkspaceDefaults.DefaultEnvironmentId,
            AllowHostNetwork = true,
            AllowProcessApps = true,
            AllowedBindPaths = ["*"],
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            CreatedByUserId = actorId,
        });
    }

    private static void ValidateQuotas(UpsertNodeGrantRequest request)
    {
        if (request.MaxDeployments is <= 0)
        {
            throw BusinessErrorException.Invalid("invalid_quota", "最大应用部署数必须大于 0。");
        }

        if (request.MaxCpuCores is <= 0 or > 1024)
        {
            throw BusinessErrorException.Invalid("invalid_quota", "最大 CPU 配额必须在 (0, 1024] 之间。");
        }

        if (request.MaxMemoryBytes is <= 0)
        {
            throw BusinessErrorException.Invalid("invalid_quota", "最大内存配额必须大于 0。");
        }
    }

    private static List<string> NormalizeBindPaths(IReadOnlyList<string>? input)
    {
        var items = (input ?? [])
            .Select(x => (x ?? string.Empty).Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (items.Contains("*", StringComparer.Ordinal))
        {
            return ["*"];
        }

        foreach (var path in items)
        {
            var normalized = path.Replace('\\', '/').TrimEnd('/');
            if (normalized.Length == 0)
            {
                normalized = "/";
            }

            if (normalized is "/" or "/etc" or "/proc" or "/sys" or "/dev" or "/var/run/docker.sock" or "/run/podman"
                || string.Equals(normalized, "c:/windows", StringComparison.OrdinalIgnoreCase))
            {
                throw BusinessErrorException.Invalid(
                    "forbidden_bind_path",
                    $"不允许将敏感系统路径 {path} 加入挂载白名单。");
            }
        }

        return items;
    }

    private static NodeGrantResponse ToResponse(NodeEnvironmentGrant grant)
    {
        var env = grant.Environment;
        return new NodeGrantResponse(
            grant.Id,
            grant.NodeId,
            grant.EnvironmentId,
            env?.Project?.Slug ?? WorkspaceDefaults.DefaultProjectSlug,
            env?.Project?.Name ?? WorkspaceDefaults.DefaultProjectName,
            env?.Slug ?? WorkspaceDefaults.DefaultEnvironmentSlug,
            env?.Name ?? WorkspaceDefaults.DefaultEnvironmentName,
            env?.Tier ?? EnvironmentTiers.Production,
            grant.AllowHostNetwork,
            grant.AllowProcessApps,
            grant.AllowedBindPaths,
            grant.MaxDeployments,
            grant.MaxCpuCores,
            grant.MaxMemoryBytes,
            grant.CreatedAtUtc,
            grant.UpdatedAtUtc);
    }
}
