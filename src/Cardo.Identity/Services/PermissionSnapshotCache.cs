using System.Collections.Concurrent;
using Cardo.Identity.Models;

namespace Cardo.Identity.Services;

/// <summary>
/// 用户有效权限的进程内缓存。权限变更提交后通过全局 epoch 同步失效，
/// 读取时校验 epoch，避免失效前开始的慢查询把旧快照回填进缓存。
/// 单例有界存储，单实例 IdP 下无需跨进程消息。
/// </summary>
public sealed class PermissionSnapshotCache
{
    private const int MaxEntries = 4096;

    private readonly ConcurrentDictionary<Guid, Entry> entries = new();
    private long epoch;

    public bool TryGet(Guid userId, out PermissionsSnapshot? snapshot)
    {
        snapshot = null;
        var current = Volatile.Read(ref epoch);

        if (!entries.TryGetValue(userId, out var entry) || entry.Epoch != current)
        {
            return false;
        }

        snapshot = entry.Snapshot;
        return true;
    }

    public async Task<PermissionsSnapshot> GetOrLoadAsync(
        Guid userId,
        Func<CancellationToken, Task<PermissionsSnapshot>> loader,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (TryGet(userId, out var cached) && cached is not null)
            {
                return cached;
            }

            var startedEpoch = Volatile.Read(ref epoch);
            var loaded = await loader(cancellationToken);

            if (Volatile.Read(ref epoch) == startedEpoch)
            {
                Store(userId, loaded, startedEpoch);
                return loaded;
            }
        }

        // 连续被并发变更打断时直接返回本轮加载结果，不写入缓存。
        return await loader(cancellationToken);
    }

    public void InvalidateAll()
    {
        Interlocked.Increment(ref epoch);
        TrimStale();
    }

    public void InvalidateUser(Guid userId)
    {
        entries.TryRemove(userId, out _);
        Interlocked.Increment(ref epoch);
        TrimStale();
    }

    public void Clear()
    {
        Interlocked.Increment(ref epoch);
        entries.Clear();
    }

    private void Store(Guid userId, PermissionsSnapshot snapshot, long entryEpoch)
    {
        entries[userId] = new Entry(snapshot, entryEpoch);

        if (entries.Count <= MaxEntries)
        {
            return;
        }

        var current = Volatile.Read(ref epoch);
        foreach (var pair in entries)
        {
            if (pair.Value.Epoch != current)
            {
                entries.TryRemove(pair.Key, out _);
            }
        }

        if (entries.Count <= MaxEntries)
        {
            return;
        }

        // 仍然超限时淘汰最早插入的条目，保证内存有界。
        var overflow = entries.Count - MaxEntries;
        foreach (var key in entries.Keys.Take(overflow))
        {
            entries.TryRemove(key, out _);
        }
    }

    private void TrimStale()
    {
        var current = Volatile.Read(ref epoch);
        var removed = 0;
        foreach (var pair in entries)
        {
            if (pair.Value.Epoch != current)
            {
                entries.TryRemove(pair.Key, out _);
                removed++;
                if (removed > MaxEntries)
                {
                    break;
                }
            }
        }
    }

    private sealed record Entry(PermissionsSnapshot Snapshot, long Epoch);
}
