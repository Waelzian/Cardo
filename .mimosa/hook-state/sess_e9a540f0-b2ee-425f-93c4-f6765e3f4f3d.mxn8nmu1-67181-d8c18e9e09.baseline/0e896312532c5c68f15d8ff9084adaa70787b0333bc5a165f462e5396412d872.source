using Cardo.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.RealtimeMap.Traffic;

/// <summary>
/// 网关落点缓存。空列表也视为已加载并缓存，避免没有网关时每秒查库；
/// 查询失败时沿用上次结果，下一次 tick 再试。
/// </summary>
public sealed class GatewayNodeCache(
    IOptions<RealtimeMapOptions> options,
    ILogger<GatewayNodeCache> logger) : IDisposable
{
    private readonly object _gate = new();
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private IReadOnlyList<GatewayMapNode> _nodes = [];
    private bool _loaded;
    private DateTimeOffset _expiresAt;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _nodes.Count;
            }
        }
    }

    /// <summary>缓存仍有效时直接返回，避免每秒创建 DbContext scope。</summary>
    public bool TryGet(out IReadOnlyList<GatewayMapNode> nodes)
    {
        lock (_gate)
        {
            if (_loaded && DateTimeOffset.UtcNow < _expiresAt)
            {
                nodes = _nodes;
                return true;
            }

            nodes = [];
            return false;
        }
    }

    public async Task<IReadOnlyList<GatewayMapNode>> GetAsync(
        IGatewayMapNodeProvider provider,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            if (_loaded && now < _expiresAt)
            {
                return _nodes;
            }
        }

        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            lock (_gate)
            {
                if (_loaded && now < _expiresAt)
                {
                    return _nodes;
                }
            }

            var nodes = await provider.GetAsync(cancellationToken);

            lock (_gate)
            {
                _nodes = nodes;
                _loaded = true;
                _expiresAt = now.AddSeconds(Math.Max(5, options.Value.GatewayCacheSeconds));
            }

            return nodes;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "读取网关坐标失败；沿用上次结果。");

            lock (_gate)
            {
                return _nodes;
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public void Dispose() => _semaphore.Dispose();
}
