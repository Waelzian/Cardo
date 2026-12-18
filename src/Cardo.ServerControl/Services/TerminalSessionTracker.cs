using System.Collections.Concurrent;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 活跃终端会话跟踪：桥接层在 WebSocket 建立后登记、输入/输出时刷新、结束时注销。
/// 对账与创建清理据此跳过仍活跃的会话，避免误关正在连接的终端。
/// </summary>
public sealed class TerminalSessionTracker
{
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _active = new();

    private readonly object _gateLock = new();
    private readonly Dictionary<Guid, ServerGate> _gates = new();

    public void Register(Guid sessionId)
        => _active[sessionId] = DateTimeOffset.UtcNow;

    public void Unregister(Guid sessionId)
        => _active.TryRemove(sessionId, out _);

    public void Touch(Guid sessionId)
    {
        if (_active.TryGetValue(sessionId, out var previous))
        {
            _active.TryUpdate(sessionId, DateTimeOffset.UtcNow, previous);
        }
    }

    public bool IsActive(Guid sessionId)
        => _active.ContainsKey(sessionId);

    /// <summary>
    /// 按服务器串行化会话创建（配额检查与插入），引用计数归零时回收信号量，避免字典无限增长。
    /// </summary>
    public async Task<IDisposable> AcquireCreateGateAsync(Guid serverId, CancellationToken cancellationToken)
    {
        ServerGate gate;
        lock (_gateLock)
        {
            if (!_gates.TryGetValue(serverId, out gate!))
            {
                gate = new ServerGate();
                _gates[serverId] = gate;
            }

            gate.References++;
        }

        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken);
        }
        catch
        {
            ReleaseGateReference(serverId, gate);
            throw;
        }

        return new GateLease(this, serverId, gate);
    }

    private void ReleaseGateReference(Guid serverId, ServerGate gate)
    {
        lock (_gateLock)
        {
            gate.References--;
            if (gate.References <= 0
                && _gates.TryGetValue(serverId, out var current)
                && ReferenceEquals(current, gate))
            {
                _gates.Remove(serverId);
            }
        }
    }

    private sealed class ServerGate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int References { get; set; }
    }

    private sealed class GateLease(TerminalSessionTracker owner, Guid serverId, ServerGate gate) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            gate.Semaphore.Release();
            owner.ReleaseGateReference(serverId, gate);
        }
    }
}
