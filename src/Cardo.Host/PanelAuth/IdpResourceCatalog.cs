using System.Net.Http.Json;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 网关模块的资源目录：通过 IdP 内部 API 读取并短时缓存，Control Plane 不直读身份库。
/// IdP 不可用时抛 503，让资源绑定的保存/编译 fail-closed。
/// </summary>
public sealed class IdpResourceCatalog(
    IdpProxyClient idp,
    IMemoryCache cache,
    ILogger<IdpResourceCatalog> logger)
    : IResourceCatalog
{
    private const string CacheKey = "cardo.control.resource_catalog";
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(30);

    public async Task<IReadOnlyList<CatalogResource>> ListAsync(CancellationToken cancellationToken)
        => await LoadAsync(cancellationToken);

    public async Task<CatalogResource?> FindAsync(string identifier, CancellationToken cancellationToken)
    {
        var items = await LoadAsync(cancellationToken);
        return items.FirstOrDefault(x => string.Equals(x.Identifier, identifier, StringComparison.Ordinal));
    }

    private async Task<IReadOnlyList<CatalogResource>> LoadAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyList<CatalogResource>? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            using var response = await idp.SendServiceAsync(
                HttpMethod.Get,
                "/api/internal/resources",
                content: null,
                source: null,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new BusinessErrorException(
                    503,
                    "idp_unavailable",
                    "身份服务不可用，无法读取业务资源目录。");
            }

            var items = await response.Content.ReadFromJsonAsync<List<CatalogResource>>(cancellationToken) ?? [];
            cache.Set(CacheKey, (IReadOnlyList<CatalogResource>)items, CacheLifetime);
            return items;
        }
        catch (BusinessErrorException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "读取 IdP 业务资源目录失败。");
            throw new BusinessErrorException(
                503,
                "idp_unavailable",
                "身份服务不可用，无法读取业务资源目录。");
        }
    }
}
