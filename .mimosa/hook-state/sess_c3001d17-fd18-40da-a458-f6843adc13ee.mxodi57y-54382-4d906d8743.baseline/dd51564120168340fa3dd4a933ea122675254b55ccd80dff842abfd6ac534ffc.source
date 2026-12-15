namespace Cardo.GatewayControl.Contracts;

public sealed record PluginInstallRequest(
    Guid PackId,
    Guid VersionId,
    IReadOnlyList<Guid>? AgentIds,
    string? Note);

public sealed record PluginUninstallRequest(string PluginName, string? Note);

public sealed record PluginInstallationAgentStatus(
    Guid AgentId,
    string Name,
    string Status,
    string? Error,
    Guid? InstanceId,
    string? InstanceName);

public sealed record PluginInstallationSkippedTarget(
    Guid? InstanceId,
    string Name,
    string ReasonCode);

public sealed record PluginInstallationResponse(
    Guid Id,
    Guid DeploymentId,
    string PluginName,
    Guid PackId,
    Guid? VersionId,
    string? Version,
    Guid? PreviousVersionId,
    string Operation,
    string Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? FinishedAt,
    string? Error,
    string? Note,
    IReadOnlyList<PluginInstallationAgentStatus> Agents,
    IReadOnlyList<PluginInstallationSkippedTarget> Skipped);

public sealed record PluginInstallationListResponse(
    Guid DeploymentId,
    IReadOnlyList<PluginInstallationResponse> Items);

public sealed record PluginInstallationStepResponse(
    Guid Id,
    Guid? AgentId,
    Guid? InstanceId,
    Guid? CommandId,
    string Stage,
    string Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? Detail,
    string? Error);

public sealed record PluginInstallationSettingsRequest(bool Enabled);

public sealed record PluginInstallationSettingsResponse(bool Enabled, int InstalledCount);
