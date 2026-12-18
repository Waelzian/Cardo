using System.Text.Json;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

/// <summary>
/// 共享物理节点环境沙箱与资源配额校验：校验 Host 网络、原生进程、宿主机挂载白名单及部署/CPU/内存配额。
/// </summary>
public sealed class NodeSandboxPolicy(
    CardoDbContext db,
    IEnvironmentContext envContext)
{
    public async Task ValidateAsync(
        Guid nodeId,
        AppPackageManifest manifest,
        Guid? excludeDeploymentId,
        CancellationToken cancellationToken)
    {
        var grant = await ResolveGrantAsync(nodeId, cancellationToken);

        ValidateCapabilities(grant, manifest);
        ValidateBindMounts(grant, manifest);
        await ValidateQuotasAsync(nodeId, grant, manifest, excludeDeploymentId, cancellationToken);
    }

    private async Task<NodeEnvironmentGrant> ResolveGrantAsync(
        Guid nodeId,
        CancellationToken cancellationToken)
    {
        var grant = await db.NodeEnvironmentGrants
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.NodeId == nodeId && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken);

        if (grant is not null)
        {
            return grant;
        }

        if (envContext.IsPlatformAdmin)
        {
            return new NodeEnvironmentGrant
            {
                NodeId = nodeId,
                EnvironmentId = envContext.EnvironmentId,
                AllowHostNetwork = true,
                AllowProcessApps = true,
                AllowedBindPaths = ["*"],
            };
        }

        throw BusinessErrorException.Forbidden(
            "node_grant_required",
            "当前环境尚未获得该节点的部署授权。");
    }

    private static void ValidateCapabilities(NodeEnvironmentGrant grant, AppPackageManifest manifest)
    {
        if (!grant.AllowHostNetwork
            && manifest.Spec.Containers.Any(c =>
                string.Equals(c.NetworkMode, "host", StringComparison.OrdinalIgnoreCase)))
        {
            throw BusinessErrorException.Forbidden(
                "sandbox_host_network_denied",
                "当前环境在此节点上禁止使用 host 网络模式。");
        }

        if (!grant.AllowProcessApps
            && (string.Equals(manifest.Spec.Runtime, "process", StringComparison.OrdinalIgnoreCase)
                || manifest.Spec.Processes.Count > 0))
        {
            throw BusinessErrorException.Forbidden(
                "sandbox_process_denied",
                "当前环境在此节点上禁止部署宿主机原生进程类应用。");
        }
    }

    private static void ValidateBindMounts(NodeEnvironmentGrant grant, AppPackageManifest manifest)
    {
        var binds = manifest.Spec.Containers.SelectMany(c => c.Binds).ToList();
        if (binds.Count == 0)
        {
            return;
        }

        if (grant.AllowedBindPaths.Count == 0)
        {
            throw BusinessErrorException.Forbidden(
                "sandbox_bind_denied",
                "当前环境在此节点上禁止挂载宿主机目录。");
        }

        var allowsAll = grant.AllowedBindPaths.Contains("*", StringComparer.Ordinal);
        foreach (var bind in binds)
        {
            if (allowsAll)
            {
                continue;
            }

            EnsureBindAllowed(bind.Source, grant.AllowedBindPaths);
        }
    }

    private static void EnsureBindAllowed(string source, IReadOnlyList<string> allowedPrefixes)
    {
        var normalized = NormalizePath(source);
        if (IsSensitiveSystemPath(normalized))
        {
            throw BusinessErrorException.Forbidden(
                "sandbox_bind_denied",
                $"禁止挂载敏感系统路径 {source}。");
        }

        foreach (var rawPrefix in allowedPrefixes)
        {
            var prefix = NormalizePath(rawPrefix);
            if (prefix.Length == 0 || prefix == "/")
            {
                continue;
            }

            var comparison = prefix.Length >= 2 && prefix[1] == ':'
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            if (string.Equals(normalized, prefix, comparison)
                || normalized.StartsWith(prefix + "/", comparison))
            {
                return;
            }
        }

        throw BusinessErrorException.Forbidden(
            "sandbox_bind_denied",
            $"宿主机路径 {source} 不在当前环境的节点挂载白名单内。");
    }

    private async Task ValidateQuotasAsync(
        Guid nodeId,
        NodeEnvironmentGrant grant,
        AppPackageManifest manifest,
        Guid? excludeDeploymentId,
        CancellationToken cancellationToken)
    {
        if (grant.MaxDeployments is null && grant.MaxCpuCores is null && grant.MaxMemoryBytes is null)
        {
            return;
        }

        var revisionIds = await db.AppDeployments
            .AsNoTracking()
            .Where(x => x.NodeId == nodeId
                        && x.EnvironmentId == envContext.EnvironmentId
                        && x.DeletedAt == null
                        && (excludeDeploymentId == null || x.Id != excludeDeploymentId))
            .Select(x => x.TargetRevisionId)
            .ToListAsync(cancellationToken);

        if (grant.MaxDeployments is { } maxDeployments && revisionIds.Count + 1 > maxDeployments)
        {
            throw BusinessErrorException.Conflict(
                "node_quota_exceeded",
                $"当前环境在此节点上的应用部署数已达配额上限（{maxDeployments}）。");
        }

        if (grant.MaxCpuCores is null && grant.MaxMemoryBytes is null)
        {
            return;
        }

        var targetIds = revisionIds.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var planJsons = targetIds.Count == 0
            ? []
            : await db.AppDeploymentRevisions
                .AsNoTracking()
                .Where(x => targetIds.Contains(x.Id))
                .Select(x => x.PlanTemplateJson)
                .ToListAsync(cancellationToken);

        double usedCpu = 0;
        long usedMem = 0;
        foreach (var json in planJsons)
        {
            var plan = DeserializePlan(json);
            if (plan is null)
            {
                continue;
            }

            usedCpu += plan.Containers.Sum(c => c.Resources?.Cpus ?? 0);
            usedMem += plan.Containers.Sum(c => c.Resources?.MemoryBytes ?? 0);
        }

        var reqCpu = manifest.Spec.Containers.Sum(c => c.Resources?.Cpus ?? 0);
        var reqMem = manifest.Spec.Containers.Sum(c => c.Resources?.MemoryBytes ?? 0);

        if (grant.MaxCpuCores is { } maxCpu && usedCpu + reqCpu > maxCpu + 0.0001)
        {
            throw BusinessErrorException.Conflict(
                "node_quota_exceeded",
                $"当前环境在此节点上的 CPU 配额不足（上限 {maxCpu:0.##} 核）。");
        }

        if (grant.MaxMemoryBytes is { } maxMemory && usedMem + reqMem > maxMemory)
        {
            throw BusinessErrorException.Conflict(
                "node_quota_exceeded",
                $"当前环境在此节点上的内存配额不足（上限 {maxMemory / (1024 * 1024)} MiB）。");
        }
    }

    private static AppPlan? DeserializePlan(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<AppPlan>(json, AppPackageManifestParser.JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string NormalizePath(string raw)
    {
        var value = (raw ?? string.Empty).Trim().Replace('\\', '/');
        return value.Length > 1 ? value.TrimEnd('/') : value;
    }

    private static bool IsSensitiveSystemPath(string normalized)
    {
        if (normalized is "/" or "/etc" or "/proc" or "/sys" or "/dev" or "/var/run/docker.sock" or "/run/podman")
        {
            return true;
        }

        return normalized.StartsWith("/etc/", StringComparison.Ordinal)
               || normalized.StartsWith("/proc/", StringComparison.Ordinal)
               || normalized.StartsWith("/sys/", StringComparison.Ordinal)
               || normalized.StartsWith("/dev/", StringComparison.Ordinal)
               || normalized.StartsWith("/run/podman/", StringComparison.Ordinal)
               || normalized.StartsWith("c:/windows", StringComparison.OrdinalIgnoreCase);
    }
}
