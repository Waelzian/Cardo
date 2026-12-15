namespace Cardo.GatewayControl.Contracts;

public sealed record CredentialSummary(
    string AdminKeyFingerprint,
    string ViewerKeyFingerprint,
    DateTimeOffset UpdatedAt);

public sealed record DeploymentSummary(
    Guid Id,
    Guid? HostNodeId,
    string? HostNodeName,
    string Name,
    string AdminUrl,
    string? DataPlaneUrl,
    string? RegionLabel,
    double? Longitude,
    double? Latitude,
    string? ApisixVersion,
    string? PluginInventoryHash,
    string? PluginCatalogHash,
    DateTimeOffset? PluginCatalogUpdatedAt,
    bool? StreamSupported,
    string? StreamProbeError,
    DateTimeOffset? StreamProbedAt,
    string IdentityMode,
    string Kind,
    bool CertificatePushEnabled,
    string? CardoAuthVersion,
    bool? CardoAuthPresent,
    GatewayCapabilities Capabilities,
    bool UnsafePluginsEnabled,
    bool NativeResourcesEnabled,
    bool PluginInstallationsEnabled,
    bool AutoReconcileEnabled,
    int AutoReconcileCooldownMinutes,
    DateTimeOffset? LastAutoReconcileAt,
    string LastHealthStatus,
    int? LastHealthLatencyMs,
    string? LastHealthError,
    DateTimeOffset? LastHealthAt,
    Guid? TargetReleaseId,
    Guid? AppliedReleaseId,
    int SortOrder,
    int ApplicationCount,
    int RouteCount,
    int ClusterCount,
    CredentialSummary? Credential,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version,
    Guid? SourceAppDeploymentId);

public sealed record DeploymentDetail(
    DeploymentSummary Summary,
    int DestinationCount,
    long? LatestSnapshotVersion,
    string? LatestReleaseStatus);

public sealed record DeploymentInitialInstanceInput(
    string? Name = null,
    string? AgentMode = null,
    string? RuntimeProvider = null,
    string? RuntimeResourceRef = null,
    int? StreamPortRangeStart = null,
    int? StreamPortRangeEnd = null,
    IReadOnlyList<GatewayEndpointInput>? Endpoints = null);

public sealed record CreateDeploymentRequest(
    string Name,
    string AdminUrl,
    string? DataPlaneUrl,
    string AdminKey,
    string ViewerKey,
    int SortOrder,
    string? Kind = null,
    bool? CertificatePushEnabled = null,
    string? CardoAuthVersion = null,
    string? RegionLabel = null,
    double? Longitude = null,
    double? Latitude = null,
    Guid? HostNodeId = null,
    string? IdentityMode = null,
    DeploymentInitialInstanceInput? InitialInstance = null);

public sealed record UpdateDeploymentRequest(
    string Name,
    string AdminUrl,
    string? DataPlaneUrl,
    int SortOrder,
    string Version,
    string? RegionLabel,
    double? Longitude,
    double? Latitude,
    bool? AutoReconcileEnabled = null,
    int? AutoReconcileCooldownMinutes = null,
    // 关联宿主节点；省略表示保持不变。
    Guid? HostNodeId = null,
    // 显式解绑宿主节点；为 true 时忽略 HostNodeId。
    bool ClearHostNode = false);

public sealed record UpdateCredentialsRequest(
    string AdminKey,
    string ViewerKey,
    bool? Verify = null);

/// <summary>轮换结果：验证状态与指纹；不含任何明文 key。</summary>
public sealed record CredentialRotationResponse(
    CredentialSummary Credential,
    bool AdminKeyValid,
    bool ViewerKeyValid,
    bool PendingActivation,
    DateTimeOffset? RotatedAt);

public sealed record UpdateIdentityModeRequest(string Mode, string Version);

public sealed record DeploymentProbeResponse(
    string HealthStatus,
    int? StatusCode,
    long LatencyMs,
    string? Version,
    bool AdminKeyValid,
    bool ViewerKeyValid,
    int PluginCount,
    int StreamPluginCount,
    bool? StreamSupported,
    string? StreamError,
    string? PluginCatalogHash,
    string? Error,
    DateTimeOffset CheckedAt,
    string? CatalogWarning = null,
    bool? CardoAuthPresent = null,
    string? CardoAuthVersion = null);

public sealed record CloneRequest(Guid TargetDeploymentId);

public sealed record CloneResponse(
    Guid SourceDeploymentId,
    Guid TargetDeploymentId,
    int Applications,
    int Routes,
    int Clusters,
    int Destinations,
    int Certificates,
    int Consumers,
    int ConsumerGroups,
    int GlobalPlugins,
    int PluginMetadata,
    int NativeResources,
    int ResourcePatches);
