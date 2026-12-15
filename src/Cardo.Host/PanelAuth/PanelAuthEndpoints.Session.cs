using System.Security.Claims;
using System.Text.Json;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

public static partial class PanelAuthEndpoints
{
    private static async Task<IResult> GetSessionAsync(
        ClaimsPrincipal principal,
        PanelOidcClient oidc,
        IOptions<IdpConnectionOptions> idpOptions,
        PlatformSettingsStore settings)
    {
        var permissions = principal.FindAll(CardoDefaults.PermissionClaim).Select(x => x.Value).ToList();
        var roles = principal.FindAll(CardoDefaults.RoleClaim).Select(x => x.Value).ToList();
        var authTime = ParseEpoch(principal.FindFirst(CardoDefaults.AuthTimeClaim)?.Value);
        var elevatedAt = ParseEpoch(principal.FindFirst(CardoDefaults.ElevatedAtClaim)?.Value);
        var breakGlass = principal.HasClaim(CardoDefaults.PanelBreakGlassClaim, "true");
        var platformName = (await settings.GetAsync(CancellationToken.None)).PlatformName;

        return Results.Ok(new PanelSessionResponse(
            Guid.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)
                ? userId
                : Guid.Empty,
            principal.Identity?.Name ?? string.Empty,
            principal.FindFirst("display_name")?.Value ?? principal.Identity?.Name ?? string.Empty,
            principal.FindFirst(ClaimTypes.Email)?.Value,
            permissions,
            roles,
            authTime,
            elevatedAt,
            breakGlass,
            string.IsNullOrWhiteSpace(platformName) ? oidc.Issuer : idpOptions.Value.NormalizedIssuer()));
    }

    private static async Task<IResult> GetConfigAsync(
        BreakGlassService breakGlass,
        PlatformSettingsStore settings,
        IOptions<IdpConnectionOptions> idpOptions,
        CancellationToken cancellationToken)
    {
        var platformName = (await settings.GetAsync(cancellationToken)).PlatformName;

        return Results.Ok(new PanelConfigResponse(
            idpOptions.Value.NormalizedIssuer(),
            await breakGlass.IsEnabledAsync(cancellationToken),
            string.IsNullOrWhiteSpace(platformName) ? "Cardo" : platformName));
    }

    private static DateTimeOffset ParseEpoch(string? value)
        => long.TryParse(value, out var epoch)
            ? DateTimeOffset.FromUnixTimeSeconds(epoch)
            : DateTimeOffset.UtcNow;
}
