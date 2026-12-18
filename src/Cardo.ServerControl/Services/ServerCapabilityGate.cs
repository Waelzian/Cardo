using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>按代理最新能力清单做下发前预检；清单缺失或离线时回退放行，由代理执行时强制校验。</summary>
internal static class ServerCapabilityGate
{
    public static async Task<BusinessErrorException?> CheckCommandAsync(
        ServerAgentRuntimeStore runtime,
        Guid serverId,
        string action,
        CancellationToken cancellationToken)
    {
        var snapshot = await runtime.GetAsync(serverId, cancellationToken);
        return EvaluateCommand(snapshot, action);
    }

    public static async Task<IReadOnlyDictionary<Guid, BusinessErrorException>> CheckCommandsAsync(
        ServerAgentRuntimeStore runtime,
        IReadOnlyCollection<Guid> serverIds,
        string action,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<Guid, BusinessErrorException>();
        if (serverIds.Count == 0
            || string.Equals(action, ServerActions.SyncInventory, StringComparison.Ordinal))
        {
            return errors;
        }

        var distinct = serverIds.Distinct().ToList();
        var snapshots = await runtime.GetManyAsync(distinct, cancellationToken);

        foreach (var serverId in distinct)
        {
            snapshots.TryGetValue(serverId, out var snapshot);
            if (EvaluateCommand(snapshot, action) is { } error)
            {
                errors[serverId] = error;
            }
        }

        return errors;
    }

    public static async Task<BusinessErrorException?> CheckCronAsync(
        ServerAgentRuntimeStore runtime,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var snapshot = await runtime.GetAsync(serverId, cancellationToken);
        return EvaluateCron(snapshot);
    }

    private static BusinessErrorException? EvaluateCommand(ServerAgentSnapshot? snapshot, string action)
    {
        if (string.Equals(action, ServerActions.SyncInventory, StringComparison.Ordinal))
        {
            return null;
        }

        var manifest = TryLoadManifest(snapshot);
        if (snapshot is null || manifest is null)
        {
            return null;
        }

        var os = (snapshot.Os ?? string.Empty).Trim().ToLowerInvariant();

        if (action.StartsWith("service.", StringComparison.Ordinal))
        {
            var linuxOnly = action is ServerActions.ServiceReload
                or ServerActions.ServiceEnable
                or ServerActions.ServiceDisable;

            if (linuxOnly)
            {
                if (os.Length > 0 && !string.Equals(os, "linux", StringComparison.Ordinal))
                {
                    return new BusinessErrorException(501, "not_supported", "当前服务器操作系统不支持该服务动作。");
                }

                return RequireCapability(manifest, "systemd");
            }

            if (string.Equals(os, "windows", StringComparison.Ordinal))
            {
                // Windows 通过 SCM 管理服务，不依赖 systemd 能力。
                return null;
            }

            if (os.Length > 0 && !string.Equals(os, "linux", StringComparison.Ordinal))
            {
                return new BusinessErrorException(501, "not_supported", "当前服务器操作系统不支持 systemd 服务动作。");
            }

            return RequireCapability(manifest, "systemd");
        }

        if (string.Equals(action, ServerActions.ProcessSignal, StringComparison.Ordinal))
        {
            return RequireCapability(manifest, "processes");
        }

        if (action.StartsWith("container.", StringComparison.Ordinal))
        {
            var error = RequireCapability(manifest, "container-ops");
            if (error is not null)
            {
                return error;
            }

            return snapshot.DockerAvailable
                ? null
                : new BusinessErrorException(409, "capability_unavailable", "服务器 Docker 当前不可用，无法执行容器操作。");
        }

        return null;
    }

    private static BusinessErrorException? EvaluateCron(ServerAgentSnapshot? snapshot)
    {
        var manifest = TryLoadManifest(snapshot);
        return manifest is null ? null : RequireCapability(manifest, "cron");
    }

    private static ServerCapabilityManifest? TryLoadManifest(ServerAgentSnapshot? snapshot)
    {
        if (snapshot is null
            || !snapshot.IsOnline
            || string.IsNullOrWhiteSpace(snapshot.CapabilityManifest))
        {
            return null;
        }

        return ServerCapabilitySupport.Parse(snapshot.CapabilityManifest);
    }

    private static BusinessErrorException? RequireCapability(
        ServerCapabilityManifest manifest,
        string capabilityName)
    {
        var entry = manifest.Capabilities.FirstOrDefault(
            x => string.Equals(x.Name, capabilityName, StringComparison.OrdinalIgnoreCase));

        if (entry is null)
        {
            return new BusinessErrorException(
                409,
                "capability_unavailable",
                $"服务器代理未报告 {capabilityName} 能力，无法执行该操作。");
        }

        if (entry.Available)
        {
            return null;
        }

        var detail = string.IsNullOrWhiteSpace(entry.ReasonDetail)
            ? string.IsNullOrWhiteSpace(entry.ReasonCode) ? "未知原因" : entry.ReasonCode
            : entry.ReasonDetail;

        if (string.Equals(entry.ReasonCode, "unsupported", StringComparison.OrdinalIgnoreCase))
        {
            return new BusinessErrorException(
                501,
                "not_supported",
                $"服务器不支持该操作（{capabilityName}）：{detail}");
        }

        return new BusinessErrorException(
            409,
            "capability_unavailable",
            $"服务器 {capabilityName} 能力不可用：{detail}");
    }
}
