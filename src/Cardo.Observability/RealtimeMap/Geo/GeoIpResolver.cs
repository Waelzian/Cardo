using System.Net;
using IP2Region.Net.Abstractions;
using IP2Region.Net.XDB;
using MaxMind.GeoIP2;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.RealtimeMap.Geo;

/// <summary>
/// 双引擎 GeoIP 的加载、状态与缓存：GeoLite2/mmdb 负责全球与 IPv6，ip2region 负责中国 IPv4。
/// 结果进入 50k 条、1 小时 TTL 的 LRU 缓存；文件缺失时应用仍可启动，状态接口报告不可用。
/// </summary>
public sealed class GeoIpResolver : IDisposable
{
    private readonly RealtimeMapOptions _options;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<GeoIpResolver> _logger;
    private readonly ReaderWriterLockSlim _lock = new(LockRecursionPolicy.NoRecursion);

    private DatabaseReader? _geoLite;
    private ISearcher? _ip2Region;
    private MemoryCache _cache;
    private DateTimeOffset? _loadedAt;
    private string? _lastError;
    private string? _geoLite2Path;
    private string? _ip2RegionPath;

    public GeoIpResolver(
        IOptions<RealtimeMapOptions> options,
        IHostEnvironment environment,
        ILogger<GeoIpResolver> logger)
    {
        _options = options.Value;
        _environment = environment;
        _logger = logger;
        _cache = CreateCache();
    }

    public void Load()
    {
        var geoPath = GeoIpPaths.ResolveGeoLite2(_options, _environment.ContentRootPath);
        var ipPath = GeoIpPaths.ResolveIp2Region(_options, _environment.ContentRootPath);

        DatabaseReader? geo = null;
        ISearcher? ip = null;
        string? error = null;

        if (File.Exists(geoPath))
        {
            try
            {
                geo = new DatabaseReader(geoPath);
            }
            catch (Exception ex)
            {
                error = $"GeoLite2 加载失败：{ex.Message}";
                _logger.LogWarning(ex, "GeoLite2 数据库加载失败：{Path}", geoPath);
            }
        }
        else
        {
            error = $"未找到 GeoLite2 数据库：{geoPath}";
        }

        if (File.Exists(ipPath))
        {
            try
            {
                ip = new Searcher(CachePolicy.Content, ipPath);
            }
            catch (Exception ex)
            {
                error = string.IsNullOrEmpty(error)
                    ? $"ip2region 加载失败：{ex.Message}"
                    : $"{error}；ip2region 加载失败：{ex.Message}";
                _logger.LogWarning(ex, "ip2region 数据库加载失败：{Path}", ipPath);
            }
        }
        else
        {
            var missing = $"未找到 ip2region 数据库：{ipPath}";
            error = string.IsNullOrEmpty(error) ? missing : $"{error}；{missing}";
        }

        _lock.EnterWriteLock();
        try
        {
            _geoLite?.Dispose();
            if (_ip2Region is IDisposable disposable)
            {
                disposable.Dispose();
            }

            _geoLite = geo;
            _ip2Region = ip;
            _geoLite2Path = geoPath;
            _ip2RegionPath = ipPath;
            _lastError = error;
            _loadedAt = DateTimeOffset.UtcNow;
            _cache.Dispose();
            _cache = CreateCache();
        }
        finally
        {
            _lock.ExitWriteLock();
        }

        if (error is null)
        {
            _logger.LogInformation(
                "GeoIP 已加载：GeoLite2={GeoPath}，ip2region={IpPath}",
                geoPath,
                ipPath);
        }
        else
        {
            _logger.LogWarning("GeoIP 未完全就绪：{Error}", error);
        }
    }

    public GeoIpStatus GetStatus()
    {
        _lock.EnterReadLock();
        try
        {
            var enabled = _options.GeoIp.Enabled;
            var provider = (_geoLite is not null, _ip2Region is not null) switch
            {
                (true, true) => "GeoLite2 + ip2region",
                (true, false) => "GeoLite2",
                (false, true) => "ip2region",
                _ => null,
            };

            return new GeoIpStatus(
                enabled && (_geoLite is not null || _ip2Region is not null),
                enabled && _geoLite is not null,
                enabled && _ip2Region is not null,
                _geoLite2Path,
                _ip2RegionPath,
                enabled
                    ? _lastError
                    : "GeoIP 未启用；设置 Observability:RealtimeMap:GeoIp:Enabled=true 并准备数据文件后重启。",
                _loadedAt,
                _cache.Count,
                enabled ? provider : null);
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    public GeoResult Resolve(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var key = address.ToString();
        _lock.EnterReadLock();
        try
        {
            if (_cache.TryGetValue(key, out GeoResult? cached) && cached is not null)
            {
                return cached;
            }

            var result = GeoIpLookup.Resolve(address, _geoLite, _ip2Region, _options, _logger);
            _cache.Set(
                key,
                result,
                new MemoryCacheEntryOptions
                {
                    Size = 1,
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(Math.Max(1, _options.CacheMinutes)),
                });

            return result;
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    public GeoResult Resolve(string ip)
    {
        if (!IPAddress.TryParse(ip.Trim(), out var address))
        {
            return GeoResult.Unknown("invalid");
        }

        return Resolve(address);
    }

    private MemoryCache CreateCache()
        => new(new MemoryCacheOptions { SizeLimit = Math.Max(1000, _options.CacheSize) });

    public void Dispose()
    {
        _lock.EnterWriteLock();
        try
        {
            _geoLite?.Dispose();
            if (_ip2Region is IDisposable disposable)
            {
                disposable.Dispose();
            }

            _cache.Dispose();
        }
        finally
        {
            _lock.ExitWriteLock();
        }

        _lock.Dispose();
    }
}
