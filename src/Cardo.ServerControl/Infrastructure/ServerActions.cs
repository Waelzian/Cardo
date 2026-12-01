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

    /// <summary>默认强制双人审批的高危动作，即使服务器未显式配置。</summary>
    public static readonly IReadOnlyList<string> DefaultApprovalRequired =
    [
        ServiceStop,
        ContainerStop,
    ];

    public static bool IsValid(string action) => All.Contains(action, StringComparer.Ordinal);

    public static bool IsReadOnlyAllowed(string action)
        => string.Equals(action, SyncInventory, StringComparison.Ordinal);

    public static bool RequiresApproval(string action, IReadOnlyCollection<string> configured)
        => configured.Contains(action, StringComparer.Ordinal)
           || DefaultApprovalRequired.Contains(action, StringComparer.Ordinal);
}
