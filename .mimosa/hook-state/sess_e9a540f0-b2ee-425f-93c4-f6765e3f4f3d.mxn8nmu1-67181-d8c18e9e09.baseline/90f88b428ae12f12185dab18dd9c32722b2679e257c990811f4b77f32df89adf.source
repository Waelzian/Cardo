using Cardo.Identity.Settings;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Cardo.Identity.Stores;

/// <summary>
/// Redis 映射写入器。Key 形如 cardo:tok:{sha256}，TTL 锚定 opaque 到期；
/// 撤销时删除映射并写入 :rev 墓碑，防止刷新把已撤销令牌复活。
/// </summary>
public sealed class RedisTokenMappingStore : ITokenMappingStore
{
    private const string WriteScript = """
        local key = KEYS[1]
        local rev = KEYS[2]
        local expected = ARGV[9]
        if redis.call('EXISTS', rev) == 1 then
            return -2
        end
        local current = tonumber(redis.call('HGET', key, 'ver') or '0')
        if expected ~= '' and tonumber(expected) ~= current then
            return -1
        end
        local ver = current + 1
        redis.call('HSET', key,
            'jwt', ARGV[1],
            'jwt_exp', ARGV[2],
            'opaque_exp', ARGV[3],
            'sub', ARGV[4],
            'client_id', ARGV[5],
            'resource', ARGV[6],
            'scope', ARGV[7],
            'sid', ARGV[8],
            'ver', ver,
            'updated_at', redis.call('TIME')[1])
        redis.call('EXPIREAT', key, tonumber(ARGV[3]))
        return ver
        """;

    private const string TombstoneScript = """
        redis.call('DEL', KEYS[1])
        if tonumber(ARGV[2]) > tonumber(ARGV[1]) then
            redis.call('SET', KEYS[2], '1')
            redis.call('EXPIREAT', KEYS[2], tonumber(ARGV[2]))
        end
        return 1
        """;

    private readonly TokenMappingOptions _options;
    private readonly IClock _clock;
    private readonly ILogger<RedisTokenMappingStore> _logger;
    private readonly object _gate = new();
    private Task<ConnectionMultiplexer?>? _connecting;
    private ConnectionMultiplexer? _connection;
    private DateTimeOffset _nextConnectAttempt;

    public RedisTokenMappingStore(
        IOptions<TokenMappingOptions> options,
        IClock clock,
        ILogger<RedisTokenMappingStore> logger)
    {
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    public bool Enabled => _options.Enabled;

    public async Task<bool> IsTombstonedAsync(string tokenHash, CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return false;
        }

        var exists = await ExecuteAsync(
            db => db.KeyExistsAsync(RevKey(tokenHash)),
            "exists",
            cancellationToken);

        return exists;
    }

    public async Task<TokenMapping?> ReadAsync(string tokenHash, CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return null;
        }

        var values = await ExecuteAsync(
            db => db.HashGetAllAsync(TokKey(tokenHash)),
            "hmget",
            cancellationToken);

        if (values is null || values.Length == 0)
        {
            return null;
        }

        var map = values.ToDictionary(
            x => x.Name.ToString(),
            x => x.Value.ToString(),
            StringComparer.Ordinal);

        var jwt = Get(map, "jwt");
        var resource = Get(map, "resource");
        var clientId = Get(map, "client_id");

        if (string.IsNullOrEmpty(jwt)
            || string.IsNullOrEmpty(resource)
            || string.IsNullOrEmpty(clientId)
            || !TryParseLong(map, "jwt_exp", out var jwtExp)
            || !TryParseLong(map, "opaque_exp", out var opaqueExp))
        {
            return null;
        }

        TryParseLong(map, "ver", out var ver);
        TryParseLong(map, "updated_at", out var updatedAt);

        return new TokenMapping(
            jwt,
            jwtExp,
            opaqueExp,
            NullIfEmpty(Get(map, "sub")),
            clientId,
            resource,
            Get(map, "scope"),
            NullIfEmpty(Get(map, "sid")),
            (int)ver,
            updatedAt);
    }

    public async Task<TokenMappingWriteResult> WriteAsync(
        AccessTokenRecord accessToken,
        CachedInternalToken internalToken,
        int? expectedVer,
        CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return new TokenMappingWriteResult(TokenMappingWriteStatus.Unavailable, 0);
        }

        var now = _clock.UtcNow;
        if (accessToken.ExpiresAt <= now || internalToken.ExpiresAt <= now)
        {
            return new TokenMappingWriteResult(TokenMappingWriteStatus.Unavailable, 0);
        }

        var result = await ExecuteAsync(
            db => db.ScriptEvaluateAsync(
                WriteScript,
                [TokKey(accessToken.TokenHash), RevKey(accessToken.TokenHash)],
                [
                    internalToken.Token,
                    internalToken.ExpiresAt.ToUnixTimeSeconds(),
                    accessToken.ExpiresAt.ToUnixTimeSeconds(),
                    accessToken.UserId?.ToString() ?? accessToken.ClientId,
                    accessToken.ClientId,
                    accessToken.ResourceIdentifier,
                    accessToken.Scope,
                    accessToken.Sid?.ToString() ?? string.Empty,
                    expectedVer?.ToString() ?? string.Empty,
                ]),
            "write",
            cancellationToken);

        if (result is null || result.IsNull)
        {
            return new TokenMappingWriteResult(TokenMappingWriteStatus.Unavailable, 0);
        }

        var ver = (long)result;
        return ver switch
        {
            -1 => new TokenMappingWriteResult(TokenMappingWriteStatus.Conflict, 0),
            -2 => new TokenMappingWriteResult(TokenMappingWriteStatus.Revoked, 0),
            _ => new TokenMappingWriteResult(TokenMappingWriteStatus.Written, (int)ver),
        };
    }

    public async Task TombstoneAsync(
        string tokenHash,
        DateTimeOffset opaqueExpiresAt,
        CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return;
        }

        var now = _clock.UtcNow;
        var opaqueExp = opaqueExpiresAt.ToUnixTimeSeconds();

        await ExecuteAsync(
            db => db.ScriptEvaluateAsync(
                TombstoneScript,
                [TokKey(tokenHash), RevKey(tokenHash)],
                [now.ToUnixTimeSeconds(), opaqueExp]),
            "tombstone",
            cancellationToken);
    }

    private async Task<T> ExecuteAsync<T>(
        Func<IDatabase, Task<T>> action,
        string operation,
        CancellationToken cancellationToken)
    {
        var connection = GetConnection();
        if (connection is null)
        {
            return default!;
        }

        try
        {
            var task = action(connection.GetDatabase());
            var timeout = Task.Delay(
                Math.Clamp(_options.OperationTimeoutMs, 50, 5000),
                CancellationToken.None);

            if (await Task.WhenAny(task, timeout) != task)
            {
                // 超时不阻塞签发/撤销；后台继续完成或失败，异常必须被观察。
                _ = task.ContinueWith(
                    t => _ = t.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default);
                _logger.LogWarning(
                    "令牌映射 Redis {Operation} 超时（{Timeout}ms）。",
                    operation,
                    _options.OperationTimeoutMs);
                return default!;
            }

            return await task;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "令牌映射 Redis {Operation} 失败。", operation);
            return default!;
        }
    }

    /// <summary>
    /// 非阻塞取连接：Redis 不可用时立即返回 null，绝不让签发/撤销路径等待 TCP/DNS 超时。
    /// 连接在后台建立；成功后 ConnectionMultiplexer 自行重连。
    /// </summary>
    private ConnectionMultiplexer? GetConnection()
    {
        if (!Enabled)
        {
            return null;
        }

        lock (_gate)
        {
            if (_connection is not null)
            {
                return _connection.IsConnected ? _connection : null;
            }

            if (_connecting is not null)
            {
                if (!_connecting.IsCompleted)
                {
                    return null;
                }

                if (_connecting.IsCompletedSuccessfully && _connecting.Result is not null)
                {
                    _connection = _connecting.Result;
                    return _connection.IsConnected ? _connection : null;
                }

                if (_clock.UtcNow < _nextConnectAttempt)
                {
                    return null;
                }
            }

            _nextConnectAttempt = _clock.UtcNow.AddSeconds(5);
            _connecting = Task.Run(Connect);
            return null;
        }
    }

    private ConnectionMultiplexer? Connect()
    {
        if (!Enabled)
        {
            return null;
        }

        try
        {
            var config = ConfigurationOptions.Parse(_options.ConnectionString);
            config.AbortOnConnectFail = false;
            config.ConnectTimeout = Math.Clamp(_options.OperationTimeoutMs, 200, 5000);
            config.SyncTimeout = Math.Clamp(_options.OperationTimeoutMs, 200, 5000);
            config.AsyncTimeout = Math.Clamp(_options.OperationTimeoutMs, 200, 5000);
            config.ConnectRetry = 2;
            return ConnectionMultiplexer.Connect(config);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "令牌映射 Redis 连接初始化失败；网关将走 resolve 兜底。");
            return null;
        }
    }

    private RedisKey TokKey(string tokenHash) => $"{_options.KeyPrefix}{tokenHash}";

    private RedisKey RevKey(string tokenHash) => $"{_options.KeyPrefix}{tokenHash}:rev";

    private static string Get(IReadOnlyDictionary<string, string> map, string key)
        => map.TryGetValue(key, out var value) ? value : string.Empty;

    private static bool TryParseLong(IReadOnlyDictionary<string, string> map, string key, out long value)
        => long.TryParse(Get(map, key), out value);

    private static string? NullIfEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;
}
