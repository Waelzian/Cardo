using System.Diagnostics;

namespace Cardo.Shared;

/// <summary>进程级运行信息，供健康检查与平台信息接口使用。</summary>
public static class PlatformRuntime
{
    private static readonly DateTimeOffset StartedAt =
        Process.GetCurrentProcess().StartTime.ToUniversalTime();

    /// <summary>当前进程已运行的秒数。</summary>
    public static long UptimeSeconds => (long)(DateTimeOffset.UtcNow - StartedAt).TotalSeconds;
}
