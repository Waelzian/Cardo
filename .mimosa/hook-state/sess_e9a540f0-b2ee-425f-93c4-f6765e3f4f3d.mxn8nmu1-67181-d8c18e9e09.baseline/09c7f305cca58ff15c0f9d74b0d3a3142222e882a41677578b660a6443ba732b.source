namespace Cardo.Certificates.Infrastructure;

public static class AcmeDefaults
{
    /// <summary>签发任务超过该时长无心跳视为中断，可重新入队。</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    /// <summary>订单超过该时长没有进展则清理并重新下单。</summary>
    public static readonly TimeSpan OrderMaxAge = TimeSpan.FromHours(24);

    /// <summary>活动订单静默超过该时长后由恢复任务重新入队。</summary>
    public static readonly TimeSpan RecoveryQuietPeriod = TimeSpan.FromMinutes(2);
}
