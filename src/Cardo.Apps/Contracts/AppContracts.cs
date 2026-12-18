namespace Cardo.Apps.Contracts;

public sealed record AppPackagePublishRequest(string Manifest, string? ReleaseNotes);

public sealed record AppPackageUpdateRequest(string Name, string? Description, string? IconUrl);

public sealed record ComposeImportRequest(
    string Content,
    string? Slug,
    string? Name,
    string? Version,
    bool? System);

public sealed record ComposeImportResponse(
    string? Manifest,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors);

public sealed record AppPackageListResponse(IReadOnlyList<AppPackageSummary> Items, int Total);

public sealed record AppStoreSummary(int Total, int System, int Deployments);

public sealed record AppPackageSummary(
    Guid Id,
    string Slug,
    string Name,
    string? Description,
    string? IconUrl,
    string Source,
    bool System,
    string? CurrentVersion,
    int VersionCount,
    int DeploymentCount,
    DateTimeOffset UpdatedAt);

public sealed record AppPackageDetail(
    AppPackageSummary Summary,
    string Manifest,
    IReadOnlyList<AppPackageVersionSummary> Versions);

public sealed record AppPackageVersionSummary(
    Guid Id,
    string Version,
    string Sha256,
    string Signature,
    string? ReleaseNotes,
    string? PublishedByName,
    DateTimeOffset PublishedAt);

public sealed record AppPackageVersionDetail(
    Guid Id,
    string Version,
    string Manifest,
    string Sha256,
    string? ReleaseNotes,
    DateTimeOffset PublishedAt);

public sealed record AppSigningKeyResponse(string PublicKey);

/// <summary>制品上传结果；Url 为控制面相对地址，agent 下载时由控制面追加短期令牌。</summary>
public sealed record AppArtifactResponse(
    Guid Id,
    string Url,
    string Sha256,
    long Size,
    string FileName);

public sealed record AppPlacementNode(
    Guid Id,
    string Name,
    bool Online,
    bool MaintenanceMode,
    string? Os,
    string? Arch,
    int CpuCores,
    long MemoryBytes,
    bool DockerAvailable,
    string? DockerVersion,
    bool AppDeployCapable,
    bool ProcessDeployCapable,
    IReadOnlyList<string> Tags,
    int DeploymentCount,
    bool Eligible,
    IReadOnlyList<string> Reasons);

public sealed record AppPlacementResponse(IReadOnlyList<AppPlacementNode> Items);

public sealed record AppPortRequest(string ContainerName, string PortName, int HostPort, string? HostIp = null);

public sealed record AppContainerResourceOverride(string ContainerName, double? Cpus, long? MemoryBytes);

public sealed record CreateAppDeploymentRequest(
    string Name,
    Guid PackageVersionId,
    string PlacementMode,
    Guid? NodeId,
    IReadOnlyList<string>? Tags,
    IReadOnlyDictionary<string, string>? Config,
    IReadOnlyDictionary<string, string>? Secrets,
    IReadOnlyList<AppPortRequest> Ports,
    IReadOnlyList<AppContainerResourceOverride>? Resources = null);

public sealed record AppDeploymentOperationRequest(
    string Action,
    Guid? PackageVersionId,
    Guid? TargetRevisionId,
    IReadOnlyDictionary<string, string>? Config,
    IReadOnlyDictionary<string, string>? Secrets,
    IReadOnlyList<AppPortRequest>? Ports,
    bool PurgeVolumes,
    IReadOnlyList<AppContainerResourceOverride>? Resources = null);

public sealed record AppDeploymentListResponse(IReadOnlyList<AppDeploymentSummary> Items, int Total);

public sealed record AppDeploymentSummary(
    Guid Id,
    string Name,
    Guid PackageId,
    string PackageSlug,
    string PackageName,
    bool System,
    string PackageVersion,
    Guid NodeId,
    string NodeName,
    string PlacementMode,
    IReadOnlyList<string> PlacementTags,
    string Status,
    string Health,
    int? TargetRevisionNumber,
    int? AppliedRevisionNumber,
    IReadOnlyList<AppDeploymentPortSummary> Ports,
    DateTimeOffset? LastCheckedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AppDeploymentPortSummary(
    string ContainerName,
    string PortName,
    string Protocol,
    int HostPort,
    int ContainerPort,
    string? HostIp = null);

public sealed record AppDeploymentDetail(
    AppDeploymentSummary Summary,
    Guid PackageVersionId,
    IReadOnlyDictionary<string, string> Config,
    IReadOnlyList<string> SecretKeys,
    IReadOnlyList<AppDeploymentRevisionSummary> Revisions,
    IReadOnlyList<AppDeploymentOperationSummary> Operations,
    AppCheckResponse? LastCheck,
    IReadOnlyList<AppContainerResourceOverride>? Resources = null);

public sealed record AppDeploymentRevisionSummary(
    Guid Id,
    int Number,
    string PackageVersion,
    string Reason,
    Guid? SourceRevisionId,
    string ContentHash,
    string? CreatedByName,
    DateTimeOffset CreatedAt);

public sealed record AppDeploymentOperationSummary(
    Guid Id,
    Guid? RevisionId,
    string Action,
    string Status,
    string? RequestedByName,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? ExpiresAt,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<AppDeploymentStepSummary> Steps);

public sealed record AppDeploymentStepSummary(
    int Sequence,
    string Phase,
    string Status,
    string? Message,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt);

public sealed record AppCheckResponse(
    DateTimeOffset CheckedAt,
    bool Ok,
    string Summary,
    string? Error,
    IReadOnlyList<AppContainerState> Containers,
    IReadOnlyList<string> Diffs);

public sealed record AppContainerState(
    string Name,
    string ContainerId,
    string State,
    string? Health,
    string Image,
    DateTimeOffset? StartedAt);
