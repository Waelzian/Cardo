using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Services;

public static partial class GatewayInstanceCapabilityEvaluator
{
    private static GatewayInstanceActionCapability? AgentOrRuntimeBlock(
        string operation,
        bool agentEnrolled,
        string? agentStatus,
        bool agentOnline,
        GatewayRuntimeCapability? runtime,
        GatewayRuntimeManifest manifest)
    {
        if (!agentEnrolled)
        {
            return Disabled(
                operation,
                GatewayRuntimeReasonCodes.AgentNotEnrolled,
                "为实例生成入网命令并在目标节点运行网关代理。");
        }

        if (string.Equals(agentStatus, "draining", StringComparison.OrdinalIgnoreCase))
        {
            return Disabled(
                operation,
                GatewayRuntimeReasonCodes.AgentDraining,
                "代理正在排空；等待排空完成或重新启用代理后再操作。");
        }

        if (!agentOnline)
        {
            return Disabled(
                operation,
                GatewayRuntimeReasonCodes.AgentOffline,
                "确认网关代理进程正在运行且证书有效，等待最近一次心跳刷新。");
        }

        if (runtime is null)
        {
            var reason = manifest.Runtimes
                             .Select(x => x.ReasonCode)
                             .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                         ?? GatewayRuntimeReasonCodes.RuntimeUnavailable;
            return Disabled(
                operation,
                reason,
                "确认实例节点上的 APISIX 容器/运行时存在且可管理；必要时重新入网代理。");
        }

        if (!string.IsNullOrWhiteSpace(runtime.ReasonCode))
        {
            return Disabled(
                operation,
                runtime.ReasonCode,
                "检查实例节点上的 APISIX 容器/运行时与配置文件后等待代理下一次心跳。");
        }

        if (!runtime.Running)
        {
            return Disabled(
                operation,
                GatewayRuntimeReasonCodes.ContainerNotRunning,
                "启动 APISIX 容器/服务后等待代理下一次心跳。");
        }

        return null;
    }
}
