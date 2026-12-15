using System.Collections.Concurrent;
using Cardo.Data.Entities;

namespace Cardo.Identity.Stores;

/// <summary>
/// 客户端认证与授权元数据的进程内缓存（含 enabled、类型、密钥哈希与回调/范围）。
/// 客户端创建、更新、删除、密钥变更或面板客户端同步提交后同步失效，
/// 只缓存哈希与元数据，不缓存明文密钥。
/// </summary>
public sealed class ClientAuthCache
{
    private const int MaxEntries = 1024;

    private readonly ConcurrentDictionary<string, Entry> entries =
        new(StringComparer.Ordinal);
    private long epoch;

    public bool TryGet(string clientId, out OidcClient? client)
    {
        client = null;
        var current = Volatile.Read(ref epoch);

        if (!entries.TryGetValue(clientId, out var entry) || entry.Epoch != current)
        {
            return false;
        }

        client = entry.Client;
        return true;
    }

    public async Task<OidcClient?> GetOrLoadAsync(
        string clientId,
        Func<CancellationToken, Task<OidcClient?>> loader,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (TryGet(clientId, out var cached))
            {
                return cached;
            }

            var startedEpoch = Volatile.Read(ref epoch);
            var loaded = await loader(cancellationToken);

            if (loaded is null)
            {
                return null;
            }

            if (Volatile.Read(ref epoch) == startedEpoch)
            {
                Store(clientId, loaded, startedEpoch);
                return loaded;
            }
        }

        return await loader(cancellationToken);
    }

    public void InvalidateAll()
    {
        Interlocked.Increment(ref epoch);
        entries.Clear();
    }

    public void Invalidate(string clientId)
    {
        entries.TryRemove(clientId, out _);
        Interlocked.Increment(ref epoch);
        entries.Clear();
    }

    private void Store(string clientId, OidcClient client, long entryEpoch)
    {
        entries[clientId] = new Entry(client, entryEpoch);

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

        var overflow = entries.Count - MaxEntries;
        foreach (var key in entries.Keys.Take(overflow))
        {
            entries.TryRemove(key, out _);
        }
    }

    private sealed record Entry(OidcClient Client, long Epoch);
}
