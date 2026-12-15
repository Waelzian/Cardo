using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

public enum GatewayOperation
{
    Reconcile,
    FixDrift,
    PluginInstall,
    AgentEnroll,
    CertificatePush,
}

/// <summary>
/// 注册表能力策略：类型决定基础权限，插件安装与证书推送再叠加实例开关。
/// 所有写操作先过这里，避免“注册表统一”变成“权限统一”。
/// </summary>
public static class GatewayCapabilityPolicy
{
    public static GatewayCapabilities For(GatewayDeployment gateway)
    {
        var managed = gateway.Kind == GatewayKinds.Managed;

        return new GatewayCapabilities(
            Configure: true,
            Publish: true,
            Reconcile: managed,
            PluginInstall: managed && gateway.PluginInstallationsEnabled,
            CertificatePush: gateway.CertificatePushEnabled,
            AgentEnroll: managed,
            DeregisterMode: managed
                ? GatewayDeregisterModes.Purge
                : GatewayDeregisterModes.RegistryOnly);
    }

    public static void Ensure(GatewayDeployment gateway, GatewayOperation operation)
    {
        var (allowed, message) = operation switch
        {
            GatewayOperation.Reconcile => (
                gateway.Kind == GatewayKinds.Managed,
                "外部网关只报告漂移，不执行自动或人工收敛；请由运营方处理。"),
            GatewayOperation.FixDrift => (
                gateway.Kind == GatewayKinds.Managed,
                "外部网关只报告漂移，不执行自动或人工收敛；请由运营方处理。"),
            GatewayOperation.PluginInstall => (
                gateway.Kind == GatewayKinds.Managed,
                "外部网关的插件由运营方安装，Cardo 不代为安装、回滚或校验。"),
            GatewayOperation.AgentEnroll => (
                gateway.Kind == GatewayKinds.Managed,
                "外部网关不能注册 Cardo 网关代理。"),
            GatewayOperation.CertificatePush => (
                gateway.CertificatePushEnabled,
                "该网关未开启证书推送能力。"),
            _ => (false, "该操作不受支持。"),
        };

        if (allowed)
        {
            return;
        }

        // 托管网关但插件安装开关关闭时，给出更准确的提示。
        if (operation == GatewayOperation.PluginInstall
            && gateway.Kind == GatewayKinds.Managed
            && !gateway.PluginInstallationsEnabled)
        {
            message = "该网关未开启插件安装。";
        }

        throw BusinessErrorException.ConflictWithDetails(
            "capability_not_supported",
            message,
            new Dictionary<string, object?>
            {
                ["operation"] = operation.ToString().ToLowerInvariant(),
                ["kind"] = gateway.Kind,
                ["reasonCode"] = ReasonCode(gateway, operation),
                ["remediation"] = Remediation(operation),
            });
    }

    private static string ReasonCode(GatewayDeployment gateway, GatewayOperation operation)
        => operation switch
        {
            GatewayOperation.PluginInstall
                when gateway.Kind == GatewayKinds.Managed && !gateway.PluginInstallationsEnabled
                => GatewayRuntimeReasonCodes.PluginInstallationsDisabled,
            GatewayOperation.CertificatePush => GatewayRuntimeReasonCodes.CertificatePushDisabled,
            _ => GatewayRuntimeReasonCodes.ExternalDeployment,
        };

    private static string Remediation(GatewayOperation operation)
        => operation switch
        {
            GatewayOperation.PluginInstall
                => "在网关部署的注册信息中开启插件安装，或改用可管理网关实例。",
            GatewayOperation.CertificatePush
                => "在网关注册信息中开启证书推送后重试。",
            _ => "将部署类型改为 managed 且由 Cardo 代理管理，或由运营方在外部网关处理。",
        };
}
