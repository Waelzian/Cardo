using System.Security.Claims;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class PlatformSecurityEndpoints
{
    public static void MapPlatformSecurityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/platform/security");

        group.MapGet("", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.PlatformSettingsRead));
        group.MapPut("", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.PlatformSettingsWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetAsync(
        PlatformSettingsStore store,
        CancellationToken cancellationToken)
        => Results.Ok(ToResponse((await store.GetAsync(cancellationToken)).Security));

    private static async Task<IResult> UpdateAsync(
        UpdateSecuritySettingsRequest request,
        PlatformSettingsStore store,
        MfaRequirementGuard mfaGuard,
        AuditLogWriter audit,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);
        var errors = SecuritySettingsValidation.Validate(request, snapshot);

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        await mfaGuard.EnsureFactorsRemainUsableAsync(
            request.MfaTotpEnabled,
            request.MfaPasskeyEnabled,
            cancellationToken);

        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.SelfRegistrationEnabled] = Bool(request.SelfRegistrationEnabled),
            [PlatformSettingKeys.PasswordMinLength] = request.PasswordMinLength.ToString(),
            [PlatformSettingKeys.PasswordRequireLetter] = Bool(request.PasswordRequireLetter),
            [PlatformSettingKeys.PasswordRequireDigit] = Bool(request.PasswordRequireDigit),
            [PlatformSettingKeys.PasswordRevokeOtherSessions] = Bool(request.PasswordRevokeOtherSessions),
            [PlatformSettingKeys.MfaPolicy] = request.MfaPolicy,
            [PlatformSettingKeys.MfaPasskeySatisfies] = Bool(request.MfaPasskeySatisfies),
            [PlatformSettingKeys.MfaTotpEnabled] = Bool(request.MfaTotpEnabled),
            [PlatformSettingKeys.MfaPasskeyEnabled] = Bool(request.MfaPasskeyEnabled),
            [PlatformSettingKeys.LockoutMaxAttempts] = request.LockoutMaxAttempts.ToString(),
            [PlatformSettingKeys.LockoutDurationMinutes] = request.LockoutDurationMinutes.ToString(),
            [PlatformSettingKeys.SessionLifetimeHours] = request.SessionLifetimeHours.ToString(),
            [PlatformSettingKeys.SessionAbsoluteLifetimeHours] = request.SessionAbsoluteLifetimeHours.ToString(),
            [PlatformSettingKeys.SessionAdminAbsoluteLifetimeHours] = request.SessionAdminAbsoluteLifetimeHours.ToString(),
            [PlatformSettingKeys.SessionStepUpWindowMinutes] = request.SessionStepUpWindowMinutes.ToString(),
            [PlatformSettingKeys.InvitationLifetimeHours] = request.InvitationLifetimeHours.ToString(),
            [PlatformSettingKeys.EmailVerificationLifetimeHours] = request.EmailVerificationLifetimeHours.ToString(),
        };

        var actorId = principal.GetUserId();
        await store.SaveAsync(values, actorId, cancellationToken);

        await audit.WriteAsync(
            "platform.security.updated",
            actorId,
            principal.Identity?.Name,
            "platform",
            null,
            null,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(ToResponse((await store.GetAsync(cancellationToken)).Security));
    }

    internal static SecuritySettingsResponse ToResponse(SecuritySettings settings)
        => new(
            settings.Registration.SelfRegistrationEnabled,
            settings.Password.MinLength,
            settings.Password.RequireLetter,
            settings.Password.RequireDigit,
            settings.Password.RevokeOtherSessions,
            settings.Mfa.Policy,
            settings.Mfa.PasskeySatisfiesMfa,
            settings.Mfa.TotpEnabled,
            settings.Mfa.PasskeyEnabled,
            settings.Lockout.MaxAttempts,
            (int)Math.Round(settings.Lockout.Duration.TotalMinutes),
            (int)Math.Round(settings.Session.Lifetime.TotalHours),
            (int)Math.Round(settings.Session.AbsoluteLifetime.TotalHours),
            (int)Math.Round(settings.Session.AdminAbsoluteLifetime.TotalHours),
            (int)Math.Round(settings.Session.StepUpWindow.TotalMinutes),
            (int)Math.Round(settings.Session.InvitationLifetime.TotalHours),
            (int)Math.Round(settings.Registration.EmailVerificationLifetime.TotalHours));

    private static string Bool(bool value) => value ? "true" : "false";
}
