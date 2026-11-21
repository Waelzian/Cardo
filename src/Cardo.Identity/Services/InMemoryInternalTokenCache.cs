using System.Collections.Concurrent;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace Cardo.Identity.Services;

/// <summary>
/// 单实例内部 JWT 缓存。条目按 opaque 令牌哈希存放，过期时间与内部 JWT 一致；
/// 维护 user/sid/client/resource 四个反向索引，撤销时按索引批量失效。
/// </summary>
public sealed class InMemoryInternalTokenCache(IMemoryCache cache, IClock clock) : IInternalTokenCache
{
    private const string KeyPrefix = "cardo.internal-token:";

    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> byUser = new();
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> bySession = new();
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> byClient =
        new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> byResource =
        new(StringComparer.Ordinal);

    public Task<CachedInternalToken?> GetAsync(string tokenHash, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(Key(tokenHash), out CachedInternalToken? token)
            && token is not null
            && token.ExpiresAt > clock.UtcNow)
        {
            return Task.FromResult<CachedInternalToken?>(token);
        }

        return Task.FromResult<CachedInternalToken?>(null);
    }

    public Task SetAsync(
        string tokenHash,
        CachedInternalToken token,
        CancellationToken cancellationToken)
    {
        var ttl = token.ExpiresAt - clock.UtcNow;
        if (ttl <= TimeSpan.Zero)
        {
            return Task.CompletedTask;
        }

        var options = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl,
        };
        options.PostEvictionCallbacks.Add(new PostEvictionCallbackRegistration
        {
            EvictionCallback = OnEvicted,
        });

        cache.Set(Key(tokenHash), token, options);

        if (token.UserId is { } userId)
        {
            AddIndex(byUser, userId, tokenHash);
        }

        if (token.Sid is { } sid)
        {
            AddIndex(bySession, sid, tokenHash);
        }

        AddIndex(byClient, token.ClientId, tokenHash);
        AddIndex(byResource, token.ResourceIdentifier, tokenHash);

        return Task.CompletedTask;
    }

    public Task RemoveAsync(string tokenHash, CancellationToken cancellationToken)
    {
        cache.Remove(Key(tokenHash));
        return Task.CompletedTask;
    }

    public Task RemoveByUserAsync(Guid userId, CancellationToken cancellationToken)
        => RemoveIndexAsync(byUser, userId);

    public Task RemoveBySessionAsync(Guid sid, CancellationToken cancellationToken)
        => RemoveIndexAsync(bySession, sid);

    public Task RemoveByClientAsync(string clientId, CancellationToken cancellationToken)
        => RemoveIndexAsync(byClient, clientId);

    public Task RemoveByResourceAsync(string resourceIdentifier, CancellationToken cancellationToken)
        => RemoveIndexAsync(byResource, resourceIdentifier);

    private Task RemoveIndexAsync<TKey>(
        ConcurrentDictionary<TKey, ConcurrentDictionary<string, byte>> index,
        TKey key)
        where TKey : notnull
    {
        if (!index.TryRemove(key, out var hashes))
        {
            return Task.CompletedTask;
        }

        foreach (var hash in hashes.Keys)
        {
            cache.Remove(Key(hash));
        }

        return Task.CompletedTask;
    }

    private static void AddIndex<TKey>(
        ConcurrentDictionary<TKey, ConcurrentDictionary<string, byte>> index,
        TKey key,
        string tokenHash)
        where TKey : notnull
        => index.GetOrAdd(key, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal))
            .TryAdd(tokenHash, 0);

    private void OnEvicted(object key, object? value, EvictionReason reason, object? state)
    {
        if (value is not CachedInternalToken token)
        {
            return;
        }

        if (token.UserId is { } userId)
        {
            RemoveFromIndex(byUser, userId, GetHash(key));
        }

        if (token.Sid is { } sid)
        {
            RemoveFromIndex(bySession, sid, GetHash(key));
        }

        RemoveFromIndex(byClient, token.ClientId, GetHash(key));
        RemoveFromIndex(byResource, token.ResourceIdentifier, GetHash(key));
    }

    private static void RemoveFromIndex<TKey>(
        ConcurrentDictionary<TKey, ConcurrentDictionary<string, byte>> index,
        TKey key,
        string tokenHash)
        where TKey : notnull
    {
        if (index.TryGetValue(key, out var hashes))
        {
            hashes.TryRemove(tokenHash, out _);

            // 索引条目为空时一并移除外层键，避免积累空壳字典。
            if (hashes.IsEmpty)
            {
                index.TryRemove(key, out _);
            }
        }
    }

    private static string GetHash(object key)
        => key is string value && value.StartsWith(KeyPrefix, StringComparison.Ordinal)
            ? value[KeyPrefix.Length..]
            : string.Empty;

    private static string Key(string tokenHash) => KeyPrefix + tokenHash;
}
