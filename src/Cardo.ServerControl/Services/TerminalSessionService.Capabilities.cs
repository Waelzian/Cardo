using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

public sealed partial class TerminalSessionService
{
    /// <summary>按最新能力清单（缺失时回退旧能力列表）预检终端/容器终端能力。</summary>
    private static (int StatusCode, string Code, string Message)? EvaluateTerminalCapability(
        ServerAgentPeer? peer,
        ServerAgentSnapshot? agent,
        bool containerRequested)
    {
        var manifest = agent is null
            ? null
            : ServerCapabilitySupport.Parse(agent.CapabilityManifest);

        if (manifest is not null)
        {
            var terminal = FindEntry(manifest, "terminal");
            if (terminal is null)
            {
                return (409, "capability_unavailable", "服务器代理未报告 terminal 能力。");
            }

            if (!terminal.Available)
            {
                var detail = string.IsNullOrWhiteSpace(terminal.ReasonDetail)
                    ? terminal.ReasonCode
                    : terminal.ReasonDetail;
                return (409, "capability_unavailable", $"当前终端能力不可用：{detail}");
            }

            var bulk = FindEntry(manifest, "bulk");
            if (bulk is null || !bulk.Available)
            {
                return (409, "capability_unavailable", "服务器代理未报告 bulk 数据通道能力。");
            }

            if (containerRequested)
            {
                if (agent is null || !agent.DockerAvailable)
                {
                    return (409, "container_unavailable", "服务器 Docker 当前不可用，无法打开容器终端。");
                }

                var container = FindEntry(manifest, "container-ops");
                if (container is null || !container.Available)
                {
                    return (409, "container_unavailable", "服务器代理不支持容器操作能力。");
                }
            }

            return null;
        }

        if (peer is not null
            && (!HasCapability(peer.Capabilities, "terminal")
                || !HasCapability(peer.Capabilities, "bulk")))
        {
            return (409, "capability_unavailable", "服务器代理未报告终端或 bulk 数据通道能力。");
        }

        IReadOnlyList<string> legacy = agent is not null
            ? ServerCommandSupport.ReadList(agent.Capabilities)
            : [];

        if (legacy.Count > 0
            && (!HasCapability(legacy, "terminal") || !HasCapability(legacy, "bulk")))
        {
            return (409, "capability_unavailable", "服务器代理未报告终端或 bulk 数据通道能力。");
        }

        if (containerRequested && agent is not null)
        {
            if (!agent.DockerAvailable)
            {
                return (409, "container_unavailable", "服务器 Docker 当前不可用，无法打开容器终端。");
            }

            if (legacy.Count > 0 && !HasCapability(legacy, "container-ops"))
            {
                return (409, "container_unavailable", "服务器代理不支持容器操作能力。");
            }
        }
        else if (containerRequested
                 && peer is not null
                 && !HasCapability(peer.Capabilities, "container-ops"))
        {
            return (409, "container_unavailable", "服务器代理不支持容器操作能力。");
        }

        return null;
    }

    private static ServerCapabilityEntry? FindEntry(ServerCapabilityManifest manifest, string name)
        => manifest.Capabilities.FirstOrDefault(
            x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));

    private static bool HasCapability(IReadOnlyList<string> values, string name)
        => values.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
}
