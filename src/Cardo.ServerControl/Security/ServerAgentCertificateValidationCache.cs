using System.Collections.Concurrent;

namespace Cardo.ServerControl.Security;

public sealed record ServerAgentIdentity(Guid ServerId, string Name);

/// <summary>
/// 已通过证书链/序列号/SAN/服务器状态校验的短期缓存，避免每个 RPC 重复做链校验与多次数据库查询。
/// 吊销、续期、停用与删除时主动失效；容量有上限，缓存不会无限增长。
/// </summary>
public sealed class ServerAgentCertificateValidationCache
{
    private const int MaxEntries = 50_000;

    private sealed record Entry(ServerAgentIdentity Identity, DateTime ExpiresAt);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public bool TryGet(string thumbprint, out ServerAgentIdentity identity)
    {
        if (_entries.TryGetValue(thumbprint, out var entry))
        {
            if (entry.ExpiresAt > DateTime.UtcNow)
            {
                identity = entry.Identity;
                return true;
            }

            _entries.TryRemove(new KeyValuePair<string, Entry>(thumbprint, entry));
        }

        identity = null!;
        return false;
    }

    public void Set(string thumbprint, ServerAgentIdentity identity, TimeSpan ttl)
    {
        if (_entries.Count >= MaxEntries && !_entries.ContainsKey(thumbprint))
        {
            _entries.Clear();
        }

        _entries[thumbprint] = new Entry(identity, DateTime.UtcNow.Add(ttl));
    }

    public void InvalidateServer(Guid serverId)
    {
        foreach (var (key, entry) in _entries)
        {
            if (entry.Identity.ServerId == serverId)
            {
                _entries.TryRemove(new KeyValuePair<string, Entry>(key, entry));
            }
        }
    }
}
