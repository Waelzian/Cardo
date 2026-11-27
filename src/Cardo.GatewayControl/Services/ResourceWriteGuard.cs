using Cardo.GatewayControl.Apisix;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 写前并发校验：用观测到的 modifiedIndex 与数据面当前值比较，外部修改后不覆盖。
/// 返回 null 表示可以写；返回文本表示阻断原因。
/// </summary>
public static class ResourceWriteGuard
{
    public static async Task<string?> CheckAsync(
        ApisixAdminClient apisix,
        ApisixConnection connection,
        string kind,
        string resourceId,
        long? expectedModifiedIndex,
        CancellationToken cancellationToken)
    {
        if (expectedModifiedIndex is null)
        {
            return null;
        }

        var live = await apisix.GetResourceAsync(connection, kind, resourceId, cancellationToken);

        if (!live.Ok)
        {
            return live.StatusCode == 404
                ? "资源已被外部删除（modifiedIndex 前置校验失败）。"
                : $"无法确认资源当前状态（HTTP {live.StatusCode}）。";
        }

        if (live.ModifiedIndex is { } current && current != expectedModifiedIndex.Value)
        {
            return $"资源已被外部修改（modifiedIndex {current} != {expectedModifiedIndex.Value}），本次不覆盖。";
        }

        return null;
    }
}
