using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

/// <summary>部署备份包（面板侧，含密钥密文），恢复到新部署。</summary>
public sealed record RestoreDeploymentRequest(
    string Backup,
    string Name,
    string AdminUrl,
    string? DataPlaneUrl,
    string AdminKey,
    string ViewerKey,
    bool DryRun = false);

public sealed record RestoreCounts(
    int Applications,
    int Routes,
    int Clusters,
    int Destinations,
    int Certificates,
    int Consumers,
    int ConsumerGroups,
    int Credentials,
    int GlobalPlugins,
    int PluginMetadata,
    int NativeResources,
    int Patches);

public sealed record RestorePreviewResponse(
    bool CanRestore,
    RestoreCounts Counts,
    IReadOnlyList<string> Conflicts,
    IReadOnlyList<string> Warnings);

public sealed record RestoreResultResponse(
    Guid DeploymentId,
    RestoreCounts Counts,
    IReadOnlyList<string> Warnings);

public sealed record BackupSummary(
    string Format,
    int FormatVersion,
    string? DeploymentName,
    long? SnapshotVersion,
    DateTimeOffset ExportedAt);
