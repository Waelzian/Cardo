using System.Security.Claims;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class OidcSettingsEndpoints
{
    public static void MapOidcSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/platform/oidc");

        group.MapGet("", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.PlatformSettingsRead));
        group.MapPut("", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.PlatformSettingsWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetAsync(
        PlatformSettingsStore store,
        CancellationToken cancellationToken)
        => Results.Ok(ToResponse((await store.GetAsync(cancellationToken)).Oidc));

    private static async Task<IResult> UpdateAsync(
        UpdateOidcSettingsRequest request,
        PlatformSettingsStore store,
        AuditLogWriter audit,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var errors = Validate(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.OidcAccessTokenLifetimeSeconds] = request.AccessTokenLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcIdTokenLifetimeSeconds] = request.IdTokenLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcRefreshTokenLifetimeDays] = request.RefreshTokenLifetimeDays.ToString(),
            [PlatformSettingKeys.OidcAuthorizationCodeLifetimeSeconds] = request.AuthorizationCodeLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcDeviceCodeLifetimeSeconds] = request.DeviceCodeLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcDevicePollIntervalSeconds] = request.DevicePollIntervalSeconds.ToString(),
            [PlatformSettingKeys.OidcInternalTokenLifetimeSeconds] = request.InternalTokenLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcInternalTokenGroupsLimit] = request.InternalTokenGroupsLimit.ToString(),
        };

        var actorId = principal.GetUserId();
        await store.SaveAsync(values, actorId, cancellationToken);

        await audit.WriteAsync(
            "platform.oidc.updated",
            actorId,
            principal.Identity?.Name,
            "platform",
            null,
            null,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(ToResponse((await store.GetAsync(cancellationToken)).Oidc));
    }

    private static Dictionary<string, string[]> Validate(UpdateOidcSettingsRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        Add(errors, "accessTokenLifetimeSeconds", request.AccessTokenLifetimeSeconds, 60, OidcSettings.MaxAccessTokenLifetimeSeconds);
        Add(errors, "idTokenLifetimeSeconds", request.IdTokenLifetimeSeconds, 60, OidcSettings.MaxIdTokenLifetimeSeconds);
        Add(errors, "refreshTokenLifetimeDays", request.RefreshTokenLifetimeDays, 1, OidcSettings.MaxRefreshTokenLifetimeDays);
        Add(errors, "authorizationCodeLifetimeSeconds", request.AuthorizationCodeLifetimeSeconds, 30, OidcSettings.MaxAuthorizationCodeLifetimeSeconds);
        Add(errors, "deviceCodeLifetimeSeconds", request.DeviceCodeLifetimeSeconds, 60, OidcSettings.MaxDeviceCodeLifetimeSeconds);
        Add(errors, "devicePollIntervalSeconds", request.DevicePollIntervalSeconds, 1, 60);
        Add(errors, "internalTokenLifetimeSeconds", request.InternalTokenLifetimeSeconds, 15, 300);
        Add(errors, "internalTokenGroupsLimit", request.InternalTokenGroupsLimit, 1, 500);

        return errors;
    }

    private static void Add(Dictionary<string, string[]> errors, string field, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            errors[field] = [$"取值需在 {min} 到 {max} 之间。"];
        }
    }

    private static OidcSettingsResponse ToResponse(OidcSettings settings)
        => new(
            settings.AccessTokenLifetimeSeconds,
            settings.IdTokenLifetimeSeconds,
            settings.RefreshTokenLifetimeDays,
            settings.AuthorizationCodeLifetimeSeconds,
            settings.DeviceCodeLifetimeSeconds,
            settings.DevicePollIntervalSeconds,
            settings.InternalTokenLifetimeSeconds,
            settings.InternalTokenGroupsLimit,
            OidcSettings.MaxAccessTokenLifetimeSeconds,
            OidcSettings.MaxIdTokenLifetimeSeconds,
            OidcSettings.MaxRefreshTokenLifetimeDays);
}
