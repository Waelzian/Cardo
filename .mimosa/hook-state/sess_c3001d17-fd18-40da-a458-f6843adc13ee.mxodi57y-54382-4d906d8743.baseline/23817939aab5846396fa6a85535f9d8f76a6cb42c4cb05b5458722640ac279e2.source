namespace Cardo.GatewayControl.Services;

/// <summary>
/// 执行器与心跳之间的控制位：取消请求、租约丢失。写入端只置位，执行器在资源步骤之间读取。
/// </summary>
public sealed class ReleaseControl
{
    private int cancelRequested;
    private int leaseLost;

    public bool CancelRequested => Volatile.Read(ref cancelRequested) != 0;

    public bool LeaseLost => Volatile.Read(ref leaseLost) != 0;

    public void RequestCancel() => Interlocked.Exchange(ref cancelRequested, 1);

    public void MarkLeaseLost() => Interlocked.Exchange(ref leaseLost, 1);
}
