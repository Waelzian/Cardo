using System.Net.Http.Json;
using Cardo.Shared;
using Microsoft.Extensions.Logging;

namespace Cardo.Host.PanelAuth;

/// <summary>Control Plane 侧的身份概览：通过 IdP 内部 API 聚合，不直读身份库。</summary>
public sealed class IdpIdentityOverviewProvider(
    IdpProxyClient idp,
    ILogger<IdpIdentityOverviewProvider> logger)
    : IIdentityOverviewProvider
{
    private static readonly IdentityOverviewSummary Unavailable = new(false, 0, 0, 0, 0, 0);

    public async Task<IdentityOverviewSummary> GetAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await idp.SendServiceAsync(
                HttpMethod.Get,
                "/api/internal/overview",
                content: null,
                source: null,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return Unavailable;
            }

            return await response.Content.ReadFromJsonAsync<IdentityOverviewSummary>(cancellationToken)
                   ?? Unavailable;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "读取 IdP 概览失败。");
            return Unavailable;
        }
    }
}
