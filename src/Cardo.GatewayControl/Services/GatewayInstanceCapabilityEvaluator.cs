using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Services;

/// <summary>按同一份运行时清单/部署策略计算实例操作可用性与原因码，界面与校验共用。</summary>
public static partial class GatewayInstanceCapabilityEvaluator
{
    public const string OperationPluginInstall = "plugin_install";
    public const string OperationPluginUninstall = "plugin_uninstall";
    public const string OperationPluginReload = "plugin_reload";
    public const string OperationStreamApply = "stream_apply";
    public const string OperationAgentEnroll = "agent_enroll";
    public const string OperationCertificatePush = "certificate_push";
    public const string OperationReconcile = "reconcile";
    public const string OperationFixDrift = "fix_drift";

    public static IReadOnlyList<GatewayInstanceActionCapability> Evaluate(
        string deploymentKind,
        bool pluginInstallationsEnabled,
        bool certificatePushEnabled,
        bool instanceEnabled,
        bool agentEnrolled,
        string? agentStatus,
        bool agentOnline,
        GatewayRuntimeManifest manifest,
        GatewayInstancePortRangeCapability portRange)
    {
        var managed = deploymentKind == "managed";
        var runtime = manifest.AvailableRuntime();
        var actions = new List<GatewayInstanceActionCapability>();

        actions.Add(AgentEnroll(managed));
        actions.Add(PluginOperation(
            OperationPluginInstall,
            managed,
            pluginInstallationsEnabled,
            instanceEnabled,
            agentEnrolled,
            agentStatus,
            agentOnline,
            runtime,
            manifest,
            GatewayRuntimeOperations.PluginInstall));
        actions.Add(PluginOperation(
            OperationPluginUninstall,
            managed,
            pluginInstallationsEnabled,
            instanceEnabled,
            agentEnrolled,
            agentStatus,
            agentOnline,
            runtime,
            manifest,
            GatewayRuntimeOperations.PluginRemove));
        actions.Add(PluginOperation(
            OperationPluginReload,
            managed,
            pluginInstallationsEnabled,
            instanceEnabled,
            agentEnrolled,
            agentStatus,
            agentOnline,
            runtime,
            manifest,
            GatewayRuntimeOperations.Reload));
        actions.Add(StreamApply(
            managed,
            instanceEnabled,
            agentEnrolled,
            agentStatus,
            agentOnline,
            runtime,
            manifest,
            portRange));
        actions.Add(CertificatePush(certificatePushEnabled));
        actions.Add(ReconcileOperation(OperationReconcile, managed, "自动收敛"));
        actions.Add(ReconcileOperation(OperationFixDrift, managed, "漂移修复"));
        return actions;
    }

    private static GatewayInstanceActionCapability AgentEnroll(bool managed)
        => managed
            ? Enabled(OperationAgentEnroll)
            : Disabled(
                OperationAgentEnroll,
                GatewayRuntimeReasonCodes.ExternalDeployment,
                "将部署类型改为 managed 后才能注册网关代理。");

    private static GatewayInstanceActionCapability PluginOperation(
        string operation,
        bool managed,
        bool installationEnabled,
        bool instanceEnabled,
        bool agentEnrolled,
        string? agentStatus,
        bool agentOnline,
        GatewayRuntimeCapability? runtime,
        GatewayRuntimeManifest manifest,
        string requiredOperation)
    {
        if (!managed)
        {
            return Disabled(
                operation,
                GatewayRuntimeReasonCodes.ExternalDeployment,
                "外部网关的插件由运营方维护，Cardo 不代为安装、卸载或回滚。");
        }

        if (!installationEnabled)
        {
            return Disabled(
                operation,
                GatewayRuntimeReasonCodes.PluginInstallationsDisabled,
                "在网关部署的注册信息中开启“允许代理安装插件”（需要 MFA）后重试。");
        }

        if (!instanceEnabled)
        {
            return Disabled(operation, "instance_disabled", "在实例表单中启用该实例。");
        }

        var block = AgentOrRuntimeBlock(operation, agentEnrolled, agentStatus, agentOnline, runtime, manifest);
        if (block is not null)
        {
            return block;
        }

        var requiresWrite = operation is OperationPluginInstall or OperationPluginUninstall;
        if (requiresWrite && !runtime!.PluginsWritable)
        {
            return Disabled(
                operation,
                GatewayRuntimeReasonCodes.PluginsReadOnly,
                runtime.PluginsPath is { Length: > 0 } path
                    ? $"为实例挂载可写插件目录（当前 {path} 只读），或使用可管理的网关实例。"
                    : "为实例挂载可写插件目录，或使用可管理的网关实例。");
        }

        if (!runtime!.HasOperation(requiredOperation))
        {
            return Disabled(
                operation,
                GatewayRuntimeReasonCodes.OperationUnsupported,
                $"确认代理上报的运行时清单包含 {requiredOperation} 操作；必要时升级代理。");
        }

        return Enabled(operation);
    }

    private static GatewayInstanceActionCapability StreamApply(
        bool managed,
        bool instanceEnabled,
        bool agentEnrolled,
        string? agentStatus,
        bool agentOnline,
        GatewayRuntimeCapability? runtime,
        GatewayRuntimeManifest manifest,
        GatewayInstancePortRangeCapability portRange)
    {
        if (!managed)
        {
            return Disabled(
                OperationStreamApply,
                GatewayRuntimeReasonCodes.ExternalDeployment,
                "外部网关不通过 Cardo 代理下发四层监听配置。");
        }

        if (!instanceEnabled)
        {
            return Disabled(OperationStreamApply, "instance_disabled", "在实例表单中启用该实例。");
        }

        var block = AgentOrRuntimeBlock(OperationStreamApply, agentEnrolled, agentStatus, agentOnline, runtime, manifest);
        if (block is not null)
        {
            return block;
        }

        if (!runtime!.ConfigWritable)
        {
            return Disabled(
                OperationStreamApply,
                GatewayRuntimeReasonCodes.ConfigReadOnly,
                runtime.ConfigPath is { Length: > 0 } path
                    ? $"为实例挂载可写配置目录（当前 {path} 只读）。"
                    : "为实例挂载可写配置目录。");
        }

        if (portRange.Start is null || portRange.End is null)
        {
            return Disabled(
                OperationStreamApply,
                GatewayRuntimeReasonCodes.PortRangeMissing,
                "在实例表单中声明四层端口段（例如 9100-9199）。");
        }

        if (!string.IsNullOrWhiteSpace(portRange.ValidationError))
        {
            return Disabled(
                OperationStreamApply,
                portRange.ValidationError!,
                "检查实例声明的端口段与运行时实际发布的端口映射是否一致。");
        }

        if (!runtime.HasOperation(GatewayRuntimeOperations.ListenersApply))
        {
            return Disabled(
                OperationStreamApply,
                GatewayRuntimeReasonCodes.OperationUnsupported,
                $"确认代理上报的运行时清单包含 {GatewayRuntimeOperations.ListenersApply} 操作。");
        }

        return Enabled(OperationStreamApply);
    }

    private static GatewayInstanceActionCapability CertificatePush(bool certificatePushEnabled)
        => certificatePushEnabled
            ? Enabled(OperationCertificatePush)
            : Disabled(
                OperationCertificatePush,
                GatewayRuntimeReasonCodes.CertificatePushDisabled,
                "在网关注册信息中开启证书推送后重试。");

    private static GatewayInstanceActionCapability ReconcileOperation(
        string operation,
        bool managed,
        string label)
        => managed
            ? Enabled(operation)
            : Disabled(
                operation,
                GatewayRuntimeReasonCodes.ExternalDeployment,
                $"外部网关只报告漂移，不执行{label}；请由运营方处理。");

    private static GatewayInstanceActionCapability Enabled(string operation)
        => new(operation, true, null, null);

    private static GatewayInstanceActionCapability Disabled(
        string operation,
        string reasonCode,
        string remediation)
        => new(operation, false, reasonCode, remediation);
}
