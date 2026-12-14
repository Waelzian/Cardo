namespace Cardo.ServerControl.Infrastructure;

/// <summary>受控动作白名单；服务端与代理端都必须以此为准。</summary>
public static class ServerActions
{
    public const string ServiceStart = "service.start";
    public const string ServiceStop = "service.stop";
    public const string ServiceRestart = "service.restart";
    public const string ServiceReload = "service.reload";
    public const string ServiceEnable = "service.enable";
    public const string ServiceDisable = "service.disable";
    public const string ContainerStart = "container.start";
    public const string ContainerStop = "container.stop";
    public const string ContainerRestart = "container.restart";
    public const string ProcessSignal = "process.signal";
    public const string SyncInventory = "host.sync_inventory";

    public static readonly IReadOnlyList<string> All =
    [
        ServiceStart,
        ServiceStop,
        ServiceRestart,
        ServiceReload,
        ServiceEnable,
        ServiceDisable,
        ContainerStart,
        ContainerStop,
        ContainerRestart,
        ProcessSignal,
        SyncInventory,
    ];

    /// <summary>允许携带 JSON 参数的动作；其余动作的参数必须为空。</summary>
    public static readonly IReadOnlyList<string> Parameterized = [ProcessSignal];

    /// <summary>process.signal 允许的信号；与代理端白名单一致。</summary>
    public static readonly IReadOnlyList<string> AllowedSignals = ["SIGTERM", "SIGKILL", "SIGHUP", "SIGINT"];

    public static bool IsValid(string action) => All.Contains(action, StringComparer.Ordinal);

    public static bool IsReadOnlyAllowed(string action)
        => string.Equals(action, SyncInventory, StringComparison.Ordinal);

    /// <summary>未显式配置时与前端推荐值一致的默认审批动作。</summary>
    public static readonly IReadOnlyList<string> DefaultApprovals =
        [ServiceStop, ContainerStop, ProcessSignal];

    /// <summary>审批要求完全由服务器自身的 <c>ApprovalActions</c> 决定；空数组表示全部免审批。</summary>
    public static bool RequiresApproval(string action, IReadOnlyCollection<string> configured)
        => configured.Contains(action, StringComparer.Ordinal);
}
