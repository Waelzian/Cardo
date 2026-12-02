using System.Collections.Concurrent;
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
    private readonly ConcurrentDictionary<Guid, ServerCounters> _counters = new();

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
        var semaphore = selector(_counters.GetOrAdd(serverId, _ => new ServerCounters(options.Value)));

        if (!await semaphore.WaitAsync(0, cancellationToken))
        {
            throw new BusinessErrorException(
                429,
                "server_capacity_exceeded",
                $"服务器并发 {kind} 已达到上限（{Math.Max(1, limit)}）。");
        }

        return new Lease(semaphore);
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
    }

    private sealed class Lease(SemaphoreSlim semaphore) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                semaphore.Release();
            }
        }
    }
}
