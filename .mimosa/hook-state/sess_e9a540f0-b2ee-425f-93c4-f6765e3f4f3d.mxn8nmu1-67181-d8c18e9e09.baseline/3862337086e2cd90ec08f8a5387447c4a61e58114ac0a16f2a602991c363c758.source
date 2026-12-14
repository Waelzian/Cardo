namespace Cardo.Apps.Contracts;

/// <summary>
/// 自由部署表单：不要求先发布应用包，控制面把结构化表单编译成 <c>cardo.dev/v1</c> manifest
/// 并登记为 freeform 包版本，再走统一的修订与下发流程。
/// </summary>
public sealed record FreeformDeploymentRequest(
    string Name,
    Guid NodeId,
    string Runtime,
    FreeformContainerSpec? Container,
    FreeformProcessSpec? Process,
    IReadOnlyDictionary<string, string>? Environment,
    IReadOnlyDictionary<string, string>? Secrets,
    IReadOnlyList<FreeformPort>? Ports,
    string PlacementMode = "node",
    IReadOnlyDictionary<string, string>? Config = null);

public sealed record FreeformContainerSpec(
    string Image,
    string? RegistryServer = null,
    string? RegistryUsername = null,
    IReadOnlyList<FreeformVolume>? Volumes = null,
    IReadOnlyList<FreeformBind>? Binds = null,
    IReadOnlyDictionary<string, string>? Files = null,
    double? Cpus = null,
    long? MemoryBytes = null,
    string? RestartPolicy = null,
    string? NetworkMode = null,
    FreeformHealthCheck? HealthCheck = null,
    IReadOnlyList<string>? PostStart = null,
    IReadOnlyList<string>? PreStop = null,
    bool ReadOnlyRootfs = false);

public sealed record FreeformPort(
    string PortName,
    int ContainerPort,
    int HostPort,
    string Protocol = "tcp");

public sealed record FreeformVolume(string Name, string ContainerPath, bool ReadOnly = false);

public sealed record FreeformBind(string Source, string ContainerPath, bool ReadOnly = false);

public sealed record FreeformHealthCheck(
    string Type,
    IReadOnlyList<string>? Command = null,
    string? Url = null,
    int? Port = null,
    int IntervalSeconds = 10,
    int TimeoutSeconds = 3,
    int Retries = 3);

public sealed record FreeformProcessSpec(
    string? ArtifactUrl,
    string? Sha256,
    string Command,
    IReadOnlyList<string>? Args = null,
    string? WorkingDir = null,
    string? User = null,
    IReadOnlyList<string>? DataDirs = null,
    string? LogMode = "journal",
    int? LogMaxSizeMB = 50,
    int? LogMaxFiles = 3,
    bool? EnableOnBoot = true,
    string? KillSignal = null,
    int? TimeoutStopSeconds = 20,
    int? RestartDelaySeconds = 5,
    string? After = null,
    string? Requires = null,
    string? ExecReload = null,
    string? CpuQuota = null,
    string? MemoryMax = null,
    string? MemoryHigh = null,
    int? TasksMax = null,
    int? LimitNOFILE = null,
    bool? NoNewPrivileges = false,
    string? ProtectSystem = null,
    IReadOnlyList<string>? ReadWritePaths = null,
    FreeformHealthCheck? HealthCheck = null,
    IReadOnlyList<FreeformArtifact>? Artifacts = null);

public sealed record FreeformArtifact(string Arch, string Url, string Sha256);

/// <summary>把现有部署的包版本另存为商店包；元数据可覆盖。</summary>
public sealed record SaveDeploymentAsPackageRequest(
    string? Slug,
    string? Name,
    string? Version,
    string? Description,
    string? ReleaseNotes);

public sealed record FreeformDeploymentResponse(
    Guid DeploymentId,
    Guid PackageId,
    string PackageSlug,
    string PackageVersion,
    string Manifest);
