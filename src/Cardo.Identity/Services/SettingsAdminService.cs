using Cardo.Identity.Settings;
using System.Reflection;
using Cardo.Identity.Contracts;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>平台/安全/OIDC 设置的读写、邮件测试与平台信息。</summary>
public sealed class SettingsAdminService(
    IdpSettingsStore store,
    IdpAuditEventWriter audit,
    MfaImpactService mfaImpact,
    IEmailSender emailSender,
    DatabaseProbe probe,
    UserService users,
    IClock clock,
    SmtpSecretProtector smtpSecrets,
    SessionSecurityReconciler sessionSecurity,
    ILogger<SettingsAdminService> logger)
{
    public async Task<IdentityBrandingSettingsResponse> UpdateBrandingAsync(
        UpdateIdentityBrandingSettingsRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string?>
        {
            [IdpSettingKeys.PlatformName] = request.PlatformName.Trim(),
        };

        if (request.Smtp is null || !request.Smtp.Enabled)
        {
            values[IdpSettingKeys.SmtpEnabled] = "false";
        }
        else
        {
            values[IdpSettingKeys.SmtpEnabled] = "true";
            values[IdpSettingKeys.SmtpHost] = request.Smtp.Host!.Trim();
            values[IdpSettingKeys.SmtpPort] = (request.Smtp.Port ?? 587).ToString();
            values[IdpSettingKeys.SmtpUser] = request.Smtp.User;
            values[IdpSettingKeys.SmtpFrom] = request.Smtp.From!.Trim();
            values[IdpSettingKeys.SmtpUseStartTls] = request.Smtp.UseStartTls ? "true" : "false";

            // 留空表示沿用已保存的密码，避免界面上回显密钥。
            if (!string.IsNullOrWhiteSpace(request.Smtp.Password))
            {
                values[IdpSettingKeys.SmtpPassword] = smtpSecrets.Protect(request.Smtp.Password);
            }
        }

        await store.SaveAsync(values, actorId, cancellationToken);
        await audit.WriteAsync(
            "identity.settings.updated",
            actorId,
            actorName,
            "identity",
            null,
            null,
            ip,
            cancellationToken);

        return ToResponse(await store.GetAsync(cancellationToken));
    }

    public async Task<TestEmailResponse> SendTestEmailAsync(string to, CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);

        try
        {
            await emailSender.SendAsync(
                snapshot.Smtp,
                to.Trim(),
                $"{(string.IsNullOrWhiteSpace(snapshot.PlatformName) ? "Cardo" : snapshot.PlatformName)} 测试邮件",
                "<p>这是一封来自 Cardo 身份服务的测试邮件。</p><p>收到即表示邮件配置可用。</p>",
                cancellationToken);

            return new TestEmailResponse(true, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "发送测试邮件失败：to={To}", to);
            return new TestEmailResponse(false, "邮件发送失败，请检查 SMTP 配置。");
        }
    }

    public async Task<SecuritySettingsResponse> UpdateSecurityAsync(
        UpdateSecuritySettingsRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var before = (await store.GetAsync(cancellationToken)).Security;

        var proposed = new MfaSettings
        {
            Policy = request.MfaPolicy,
            PasskeySatisfiesMfa = request.MfaPasskeySatisfies,
            TotpEnabled = request.MfaTotpEnabled,
            PasskeyEnabled = request.MfaPasskeyEnabled,
        };

        await mfaImpact.EnsureSafeAsync(
            before.Mfa,
            proposed,
            targetUserId: null,
            actorId,
            actorName,
            ip,
            cancellationToken);

        var values = new Dictionary<string, string?>
        {
            [IdpSettingKeys.SelfRegistrationEnabled] = Bool(request.SelfRegistrationEnabled),
            [IdpSettingKeys.PasswordMinLength] = request.PasswordMinLength.ToString(),
            [IdpSettingKeys.PasswordRequireLetter] = Bool(request.PasswordRequireLetter),
            [IdpSettingKeys.PasswordRequireDigit] = Bool(request.PasswordRequireDigit),
            [IdpSettingKeys.PasswordRevokeOtherSessions] = Bool(request.PasswordRevokeOtherSessions),
            [IdpSettingKeys.MfaPolicy] = request.MfaPolicy,
            [IdpSettingKeys.MfaPasskeySatisfies] = Bool(request.MfaPasskeySatisfies),
            [IdpSettingKeys.MfaTotpEnabled] = Bool(request.MfaTotpEnabled),
            [IdpSettingKeys.MfaPasskeyEnabled] = Bool(request.MfaPasskeyEnabled),
            [IdpSettingKeys.LockoutMaxAttempts] = request.LockoutMaxAttempts.ToString(),
            [IdpSettingKeys.LockoutDurationMinutes] = request.LockoutDurationMinutes.ToString(),
            [IdpSettingKeys.SessionLifetimeHours] = request.SessionLifetimeHours.ToString(),
            [IdpSettingKeys.SessionAbsoluteLifetimeHours] = request.SessionAbsoluteLifetimeHours.ToString(),
            [IdpSettingKeys.SessionAdminAbsoluteLifetimeHours] = request.SessionAdminAbsoluteLifetimeHours.ToString(),
            [IdpSettingKeys.SessionStepUpWindowMinutes] = request.SessionStepUpWindowMinutes.ToString(),
            [IdpSettingKeys.InvitationLifetimeHours] = request.InvitationLifetimeHours.ToString(),
            [IdpSettingKeys.EmailVerificationLifetimeHours] = request.EmailVerificationLifetimeHours.ToString(),
        };

        await store.SaveAsync(values, actorId, cancellationToken);
        var after = (await store.GetAsync(cancellationToken)).Security;
        var reconciled = await sessionSecurity.ReconcileAsync(before, after, cancellationToken);

        await audit.WriteAsync(
            "identity.security.updated",
            actorId,
            actorName,
            "platform",
            null,
            System.Text.Json.JsonSerializer.Serialize(new
            {
                expired_sessions = reconciled.ExpiredSessions,
                mfa_revoked_sessions = reconciled.MfaRevokedSessions,
            }),
            ip,
            cancellationToken);

        return ToResponse(after);
    }

    public async Task<OidcSettingsResponse> UpdateOidcAsync(
        UpdateOidcSettingsRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string?>
        {
            [IdpSettingKeys.OidcAccessTokenLifetimeSeconds] = request.AccessTokenLifetimeSeconds.ToString(),
            [IdpSettingKeys.OidcIdTokenLifetimeSeconds] = request.IdTokenLifetimeSeconds.ToString(),
            [IdpSettingKeys.OidcRefreshTokenLifetimeDays] = request.RefreshTokenLifetimeDays.ToString(),
            [IdpSettingKeys.OidcAuthorizationCodeLifetimeSeconds] = request.AuthorizationCodeLifetimeSeconds.ToString(),
            [IdpSettingKeys.OidcDeviceCodeLifetimeSeconds] = request.DeviceCodeLifetimeSeconds.ToString(),
            [IdpSettingKeys.OidcDevicePollIntervalSeconds] = request.DevicePollIntervalSeconds.ToString(),
            [IdpSettingKeys.OidcInternalTokenLifetimeSeconds] = request.InternalTokenLifetimeSeconds.ToString(),
            [IdpSettingKeys.OidcInternalTokenGroupsLimit] = request.InternalTokenGroupsLimit.ToString(),
        };

        await store.SaveAsync(values, actorId, cancellationToken);
        await audit.WriteAsync(
            "identity.oidc.updated",
            actorId,
            actorName,
            "platform",
            null,
            null,
            ip,
            cancellationToken);

        return ToResponse((await store.GetAsync(cancellationToken)).Oidc);
    }

    public async Task<IdpInfoResponse> GetInfoAsync(CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);
        var probeResult = await probe.TestAsync(cancellationToken);
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.1.0";

        return new IdpInfoResponse(
            snapshot.PlatformName,
            version,
            snapshot.Issuer,
            snapshot.InitializedAt,
            probeResult.Success ? probeResult.Version : null,
            await users.CountAsync(cancellationToken),
            clock.UtcNow,
            PlatformRuntime.UptimeSeconds);
    }

    public static IdentityBrandingSettingsResponse ToResponse(IdpSettingsSnapshot snapshot)
        => new(
            snapshot.PlatformName,
            new SmtpSettingsView(
                snapshot.Smtp.Enabled,
                snapshot.Smtp.Host,
                snapshot.Smtp.Port,
                snapshot.Smtp.User,
                !string.IsNullOrWhiteSpace(snapshot.Smtp.Password),
                snapshot.Smtp.From,
                snapshot.Smtp.UseStartTls));

    public static SecuritySettingsResponse ToResponse(SecuritySettings settings)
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

    public static OidcSettingsResponse ToResponse(OidcSettings settings)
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

    private static string Bool(bool value) => value ? "true" : "false";

}
