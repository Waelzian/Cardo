namespace Cardo.ServerControl.Services;

public sealed partial class ServerManagementService
{
    private static readonly object UpdateGateSync = new();
    private static readonly Dictionary<Guid, UpdateGate> UpdateGates = new();

    /// <summary>按服务器串行化更新，避免并发修改导致配置版本交错下发。</summary>
    private static async Task<IDisposable> AcquireUpdateGateAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        UpdateGate gate;
        lock (UpdateGateSync)
        {
            if (!UpdateGates.TryGetValue(serverId, out gate!))
            {
                gate = new UpdateGate();
                UpdateGates[serverId] = gate;
            }

            gate.References++;
        }

        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken);
        }
        catch
        {
            ReleaseUpdateGate(serverId, gate);
            throw;
        }

        return new UpdateGateLease(serverId, gate);
    }

    private static void ReleaseUpdateGate(Guid serverId, UpdateGate gate)
    {
        lock (UpdateGateSync)
        {
            gate.References--;
            if (gate.References <= 0
                && UpdateGates.TryGetValue(serverId, out var current)
                && ReferenceEquals(current, gate))
            {
                UpdateGates.Remove(serverId);
            }
        }
    }

    private sealed class UpdateGate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int References { get; set; }
    }

    private sealed class UpdateGateLease(Guid serverId, UpdateGate gate) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            gate.Semaphore.Release();
            ReleaseUpdateGate(serverId, gate);
        }
    }
}
