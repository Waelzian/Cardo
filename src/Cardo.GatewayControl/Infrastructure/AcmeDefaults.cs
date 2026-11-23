namespace Cardo.GatewayControl.Infrastructure;

/// <summary>ACME 签发的时间口径，续期扫描、启动恢复与订单恢复共用。</summary>
public static class AcmeDefaults
{
    /// <summary>超过该时长没有更新，视为签发任务中断。覆盖 AliCloud 最长 DNS 传播与订单等待。</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    /// <summary>订单超过该时长没有进展，清理 DNS 并失败重下单。</summary>
    public static readonly TimeSpan OrderMaxAge = TimeSpan.FromHours(24);

    /// <summary>恢复扫描的冷却时间，避免同一订单被反复入队。</summary>
    public static readonly TimeSpan RecoveryQuietPeriod = TimeSpan.FromMinutes(2);
}
