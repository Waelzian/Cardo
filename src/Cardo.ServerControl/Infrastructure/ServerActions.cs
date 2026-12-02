namespace Cardo.ServerControl.Infrastructure;

/// <summary>受控动作白名单；服务端与代理端都必须以此为准。</summary>
public static class ServerActions
{
    public const string ServiceStart = "service.start";
    public const string ServiceStop = "service.stop";
    public const string ServiceRestart = "service.restart";
    public const string ContainerStart = "container.start";
    public const string ContainerStop = "container.stop";
    public const string ContainerRestart = "container.restart";
    public const string SyncInventory = "host.sync_inventory";

    public static readonly IReadOnlyList<string> All =
    [
        ServiceStart,
        ServiceStop,
        ServiceRestart,
        ContainerStart,
        ContainerStop,
        ContainerRestart,
        SyncInventory,
    ];

    public static bool IsValid(string action) => All.Contains(action, StringComparer.Ordinal);

    public static bool IsReadOnlyAllowed(string action)
        => string.Equals(action, SyncInventory, StringComparison.Ordinal);

    /// <summary>未显式配置时与前端推荐值一致的默认审批动作。</summary>
    public static readonly IReadOnlyList<string> DefaultApprovals = [ServiceStop, ContainerStop];

    /// <summary>审批要求由服务器自身的 <c>ApprovalActions</c> 决定；留空按推荐默认值处理。</summary>
    public static bool RequiresApproval(string action, IReadOnlyCollection<string> configured)
    {
        var effective = configured.Count > 0 ? configured : DefaultApprovals;
        return effective.Contains(action, StringComparer.Ordinal);
    }
}
