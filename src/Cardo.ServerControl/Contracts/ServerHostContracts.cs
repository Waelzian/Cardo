namespace Cardo.ServerControl.Contracts;

/// <summary>单条进程快照；按需拉取，不进入时序库。</summary>
public sealed record ServerProcessInfo(
    int Pid,
    int ParentPid,
    string Name,
    string User,
    double CpuPercent,
    long MemoryBytes,
    string Command,
    string State);

/// <summary>监听端口与关联进程。</summary>
public sealed record ServerListenPortInfo(
    string Protocol,
    string LocalAddress,
    int Port,
    string State,
    int Pid,
    string ProcessName);

public sealed record ServerProcessListResponse(
    Guid ServerId,
    DateTimeOffset? CollectedAt,
    IReadOnlyList<ServerProcessInfo> Processes,
    IReadOnlyList<ServerListenPortInfo> Ports,
    bool Truncated);

public sealed record ServerServiceDetailResponse(
    string Name,
    string Description,
    string ActiveState,
    string SubState,
    string UnitFileState,
    int MainPid,
    long MemoryBytes,
    string FragmentPath);

/// <summary>实时日志源；file 源由代理按文件根白名单与符号链接规则校验。</summary>
public static class ServerLogSources
{
    public const string Systemd = "systemd";
    public const string File = "file";
    public const string Container = "container";

    public static bool IsValid(string value) => value is Systemd or File or Container;
}
