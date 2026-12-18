using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 每服务器并发配额：终端会话与文件传输各一组信号量。
/// 超出上限立即拒绝（429），不再排队，避免单个账号把目标机与面板资源占满。
/// </summary>
public sealed class ServerConcurrencyLimiter(IOptions<ServerRecordingOptions> options)
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, ServerCounters> _counters = new();

    public Task<IDisposable> AcquireTerminalAsync(Guid serverId, CancellationToken cancellationToken)
        => AcquireAsync(
            serverId,
            counters => counters.Terminals,
            options.Value.MaxTerminalSessionsPerServer,
            "terminal_sessions",
            cancellationToken);

    public Task<IDisposable> AcquireTransferAsync(Guid serverId, CancellationToken cancellationToken)
        => AcquireAsync(
            serverId,
            counters => counters.Transfers,
            options.Value.MaxConcurrentTransfersPerServer,
            "file_transfers",
            cancellationToken);

    private async Task<IDisposable> AcquireAsync(
        Guid serverId,
        Func<ServerCounters, SemaphoreSlim> selector,
        int limit,
        string kind,
        CancellationToken cancellationToken)
    {
        ServerCounters counters;
        lock (_gate)
        {
            if (!_counters.TryGetValue(serverId, out counters!))
            {
                counters = new ServerCounters(options.Value);
                _counters[serverId] = counters;
            }

            counters.Leases++;
        }

        var semaphore = selector(counters);
        var acquired = false;

        try
        {
            acquired = await semaphore.WaitAsync(0, cancellationToken);
            if (!acquired)
            {
                throw new BusinessErrorException(
                    429,
                    "quota_exceeded",
                    $"服务器并发 {kind} 已达到上限（{Math.Max(1, limit)}）。");
            }

            acquired = true;
            return new Lease(this, serverId, counters, semaphore);
        }
        catch
        {
            if (acquired)
            {
                semaphore.Release();
            }

            ReleaseCounterReference(serverId, counters);
            throw;
        }
    }

    private void ReleaseLease(
        Guid serverId,
        ServerCounters counters,
        SemaphoreSlim semaphore)
    {
        semaphore.Release();
        ReleaseCounterReference(serverId, counters);
    }

    private void ReleaseCounterReference(Guid serverId, ServerCounters counters)
    {
        lock (_gate)
        {
            counters.Leases--;
            if (counters.Leases <= 0
                && _counters.TryGetValue(serverId, out var current)
                && ReferenceEquals(current, counters))
            {
                _counters.Remove(serverId);
            }
        }
    }

    private sealed class ServerCounters
    {
        public ServerCounters(ServerRecordingOptions options)
        {
            Terminals = new SemaphoreSlim(Math.Max(1, options.MaxTerminalSessionsPerServer));
            Transfers = new SemaphoreSlim(Math.Max(1, options.MaxConcurrentTransfersPerServer));
        }

        public SemaphoreSlim Terminals { get; }

        public SemaphoreSlim Transfers { get; }

        public int Leases { get; set; }
    }

    private sealed class Lease(
        ServerConcurrencyLimiter owner,
        Guid serverId,
        ServerCounters counters,
        SemaphoreSlim semaphore) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.ReleaseLease(serverId, counters, semaphore);
            }
        }
    }
}
