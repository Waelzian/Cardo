using Cardo.Identity.Settings;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Cardo.Identity.Stores;

public sealed partial class RedisTokenMappingStore
{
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
