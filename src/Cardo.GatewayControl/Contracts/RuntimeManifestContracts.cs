namespace Cardo.GatewayControl.Contracts;

/// <summary>代理上报的容器端口到宿主端口映射；四层监听与指标端点都依赖它。</summary>
public sealed record GatewayPortMapping(
    int ContainerPort,
    string? HostIp,
    int HostPort,
    string Protocol);

/// <summary>单个运行时提供者的能力快照；v1 代理的 executors[] 也会归一到这里。</summary>
public sealed record GatewayRuntimeCapability(
    string Kind,
    bool Available,
    string? ReasonCode,
    string EngineName,
    string? EngineVersion,
    bool Running,
    string? Image,
    string? ResourceRef,
    string? ConfigPath,
    string? PluginsPath,
    bool ConfigWritable,
    bool PluginsWritable,
    IReadOnlyList<string> Operations,
    int? StreamPortRangeStart,
    int? StreamPortRangeEnd)
{
    public bool HasOperation(string operation)
        => Operations.Contains(operation, StringComparer.Ordinal);
}

/// <summary>
/// 能力清单 v2 的归一化视图。控制面不再按操作系统或代理名称猜测能力，
/// 只按 runtimes[].operations 与 writable 判断命令能否下发。
/// </summary>
public sealed record GatewayRuntimeManifest(
    int SchemaVersion,
    IReadOnlyList<GatewayRuntimeCapability> Runtimes,
    string? ApisixVersion,
    IReadOnlyList<string> HttpPlugins,
    IReadOnlyList<string> StreamPlugins,
    bool StreamEnabled,
    IReadOnlyList<GatewayPortMapping> PortMappings,
    string? ConfigHash)
{
    public static GatewayRuntimeManifest Empty { get; } = new(
        0,
        [],
        null,
        [],
        [],
        false,
        [],
        null);

    public GatewayRuntimeCapability? AvailableRuntime(string? kind = null)
        => Runtimes.FirstOrDefault(x => x.Available
                                        && (kind is null
                                            || string.Equals(
                                                NormalizeKind(x.Kind),
                                                NormalizeKind(kind),
                                                StringComparison.Ordinal)));

    public bool Supports(string operation)
        => Runtimes.Any(x => x.Available && x.HasOperation(operation));

    public bool HasWritablePlugins()
        => Runtimes.Any(x => x.Available && x.PluginsWritable);

    public bool HasWritableConfig()
        => Runtimes.Any(x => x.Available && x.ConfigWritable);

    public GatewayPortMapping? FindMapping(int containerPort, string protocol)
        => PortMappings.FirstOrDefault(x => x.ContainerPort == containerPort
                                            && string.Equals(x.Protocol, protocol, StringComparison.OrdinalIgnoreCase));

    public static string NormalizeKind(string? kind)
        => kind?.Trim().ToLowerInvariant() switch
        {
            "podman" => GatewayRuntimeKinds.Podman,
            "docker" => GatewayRuntimeKinds.Docker,
            null or "" => string.Empty,
            var value => value,
        };
}

public static class GatewayRuntimeKinds
{
    public const string Podman = "container.podman";
    public const string Docker = "container.docker";
    public const string HostSystemd = "host.systemd";
}

public static class GatewayRuntimeOperations
{
    public const string PluginInstall = "plugin.install";
    public const string PluginRemove = "plugin.remove";
    public const string PluginVerify = "plugin.verify";
    public const string ConfigRead = "config.read";
    public const string ConfigWrite = "config.write";
    public const string ListenersApply = "listeners.apply";
    public const string Reload = "reload";
    public const string Restart = "restart";
    public const string MetricsDescribe = "metrics.describe";
}

public static class GatewayRuntimeReasonCodes
{
    public const string RuntimeMissing = "runtime_missing";
    public const string RuntimeUnavailable = "runtime_unavailable";
    public const string ContainerMissing = "container_missing";
    public const string ContainerNotRunning = "container_not_running";
    public const string PermissionDenied = "permission_denied";
    public const string PluginsReadOnly = "plugins_read_only";
    public const string ConfigReadOnly = "config_read_only";
    public const string PortNotPublished = "port_not_published";
    public const string PortOutOfRange = "port_out_of_range";
    public const string PortRangeMissing = "port_range_missing";
    public const string OperationUnsupported = "operation_unsupported";
    public const string AgentNotEnrolled = "agent_not_enrolled";
    public const string AgentOffline = "agent_offline";
    public const string AgentDraining = "agent_draining";
    public const string ExternalDeployment = "external_deployment";
    public const string PluginInstallationsDisabled = "plugin_installations_disabled";
    public const string CertificatePushDisabled = "certificate_push_disabled";
    public const string MetricsNotConfigured = "metrics_not_configured";
}
