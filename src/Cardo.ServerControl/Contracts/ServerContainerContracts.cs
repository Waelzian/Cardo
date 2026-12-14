namespace Cardo.ServerControl.Contracts;

// 容器工作台读模型。字段名与 Agent 的 dockerapi JSON 一一对应（camelCase 反序列化）。

public sealed record ServerImageSummary(
    string Id,
    IReadOnlyList<string> Tags,
    long Size,
    long CreatedAt,
    IReadOnlyDictionary<string, string>? Labels,
    long Containers);

public sealed record ServerVolumeSummary(
    string Name,
    string Driver,
    string Mountpoint,
    string? CreatedAt,
    int RefCount,
    IReadOnlyList<string> UsedBy);

public sealed record ServerNetworkContainer(string Id, string Name, string Ipv4);

public sealed record ServerNetworkSummary(
    string Id,
    string Name,
    string Driver,
    string Scope,
    bool Internal,
    string Subnet,
    string Gateway,
    IReadOnlyList<ServerNetworkContainer> Containers);

public sealed record ServerContainerPort(
    int ContainerPort,
    int HostPort,
    string? HostIp,
    string Protocol);

public sealed record ServerContainerSummary(
    string Id,
    string Name,
    string Image,
    string Command,
    long Created,
    string State,
    string Status,
    string? Health,
    IReadOnlyList<ServerContainerPort> Ports,
    IReadOnlyDictionary<string, string>? Labels,
    string? Stack,
    string? Service);

public sealed record ServerContainerMountDetail(
    string Type,
    string Source,
    string Destination,
    bool ReadOnly);

public sealed record ServerContainerDetail(
    string Id,
    string Name,
    string Image,
    string? ImageId,
    string State,
    string? Status,
    string? Health,
    int RestartCount,
    long CreatedAt,
    long StartedAt,
    long FinishedAt,
    int ExitCode,
    string? Command,
    IReadOnlyList<string>? Args,
    IReadOnlyList<string>? Entrypoint,
    string? WorkingDir,
    string? User,
    IReadOnlyList<string> Env,
    IReadOnlyDictionary<string, string>? Labels,
    IReadOnlyList<ServerContainerPort> Ports,
    IReadOnlyList<ServerContainerMountDetail> Mounts,
    IReadOnlyList<string> Networks,
    string? RestartPolicy,
    string? NetworkMode,
    long? CpuQuota,
    long? MemoryLimit,
    string? LogPath);

public sealed record ServerContainerStats(
    double CpuPercent,
    ulong MemoryUsage,
    ulong MemoryLimit,
    double MemoryPercent,
    ulong NetworkRx,
    ulong NetworkTx,
    ulong BlockRead,
    ulong BlockWrite,
    ulong Pids,
    long SampledAt);

public sealed record ServerStackContainer(
    string Id,
    string Name,
    string State,
    string? Health,
    string Image,
    string Service);

public sealed record ServerStackService(
    string Name,
    string Image,
    IReadOnlyList<ServerStackContainer> Containers);

public sealed record ServerStackSummary(
    string Name,
    IReadOnlyList<ServerStackService> Services,
    IReadOnlyList<ServerStackContainer> Containers,
    int Running,
    int Total);

public sealed record ServerContainerOperationResult(string Message, IReadOnlyList<string>? Deleted);

/// <summary>镜像拉取：私有仓库凭据只透传给节点，不落库、不落日志。</summary>
public sealed record PullServerImageRequest(
    string Reference,
    string? RegistryServer = null,
    string? Username = null,
    string? Password = null);

public sealed record TagServerImageRequest(string Source, string Target);

public sealed record CreateServerVolumeRequest(string Name, string? Driver = null);

public sealed record CreateServerNetworkRequest(
    string Name,
    string? Driver = null,
    string? Subnet = null,
    string? Gateway = null,
    bool Internal = false);

public sealed record AttachServerNetworkRequest(string ContainerId);

public sealed record RemoveServerContainerRequest(bool Force = true, bool RemoveVolumes = false);

public sealed record DeployServerStackRequest(
    string Yaml,
    bool PurgeVolumes = false,
    string? RegistryServer = null,
    string? Username = null,
    string? Password = null);

public sealed record ValidateServerStackResponse(IReadOnlyList<string> Warnings);
