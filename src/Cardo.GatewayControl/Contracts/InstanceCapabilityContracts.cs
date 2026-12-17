namespace Cardo.GatewayControl.Contracts;

public sealed record GatewayInstanceCapabilityResponse(
    Guid InstanceId,
    Guid DeploymentId,
    string DeploymentKind,
    string InstanceName,
    bool Enabled,
    bool AgentEnrolled,
    Guid? AgentId,
    string? AgentName,
    string? AgentStatus,
    bool AgentOnline,
    DateTimeOffset? ObservedAt,
    DateTimeOffset? AgentLastSeenAt,
    bool Stale,
    string? ManifestError,
    IReadOnlyList<GatewayInstanceRuntimeCapability> Runtimes,
    GatewayInstancePortRangeCapability PortRange,
    GatewayInstancePluginCapability Plugins,
    GatewayInstanceCertificateCapability Certificate,
    GatewayInstanceMetricsCapability Metrics,
    IReadOnlyList<GatewayInstanceActionCapability> Actions);

public sealed record GatewayInstanceRuntimeCapability(
    string Kind,
    bool Available,
    string? ReasonCode,
    string? EngineName,
    string? EngineVersion,
    bool Running,
    string? Image,
    string? ResourceRef,
    string? ConfigPath,
    string? PluginsPath,
    bool ConfigWritable,
    bool PluginsWritable,
    IReadOnlyList<string> Operations);

public sealed record GatewayInstancePortRangeCapability(
    int? Start,
    int? End,
    string? Source,
    string? ValidationError,
    IReadOnlyList<GatewayPortMapping> ObservedMappings);

public sealed record GatewayInstancePluginCapability(
    bool InstallationEnabled,
    bool Supported,
    bool Writable,
    string? Path);

public sealed record GatewayInstanceCertificateCapability(
    bool PushEnabled,
    string? AgentStatus,
    string? Serial,
    DateTimeOffset? ExpiresAt,
    bool ReenrollRequired);

public sealed record GatewayInstanceMetricsCapability(
    bool Configured,
    string? Endpoint,
    string? ReasonCode);

public sealed record GatewayInstanceActionCapability(
    string Operation,
    bool Enabled,
    string? ReasonCode,
    string? Remediation);
