namespace Cardo.Host.PanelAuth;

/// <summary>
/// 进程内按面板会话 sid 的单飞闸门：并发请求只允许一个执行 refresh，
/// 其余等待后复用已被刷新的会话。跨 Host 实例仍由数据库条件更新保证正确性。
/// </summary>
public sealed class PanelRefreshGate
{
    private readonly object sync = new();
    private readonly Dictionary<string, Gate> gates = new(StringComparer.Ordinal);

    public async Task<IAsyncDisposable> AcquireAsync(string sid, CancellationToken cancellationToken)
    {
        Gate gate;
        lock (sync)
        {
            if (!gates.TryGetValue(sid, out gate!))
            {
                gate = new Gate();
                gates[sid] = gate;
            }

            gate.Waiters++;
        }

        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken);
        }
        catch
        {
            lock (sync)
            {
                gate.Waiters--;
                if (gate.Waiters <= 0 && gates.TryGetValue(sid, out var current) && ReferenceEquals(current, gate))
                {
                    gates.Remove(sid);
                }
            }

            throw;
        }

        return new Lease(this, sid, gate);
    }

    private void Release(string sid, Gate gate)
    {
        gate.Semaphore.Release();

        lock (sync)
        {
            gate.Waiters--;
            if (gate.Waiters <= 0 && gates.TryGetValue(sid, out var current) && ReferenceEquals(current, gate))
            {
                gates.Remove(sid);
            }
        }
    }

    private sealed class Gate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int Waiters { get; set; }
    }

    private sealed class Lease(PanelRefreshGate owner, string sid, Gate gate) : IAsyncDisposable
    {
        private int disposed;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                owner.Release(sid, gate);
            }

            return ValueTask.CompletedTask;
        }
    }
}
