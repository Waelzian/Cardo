using System.Net.Mail;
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
    PlatformSettingsStore store,
    AuditEventWriter audit,
    MfaImpactService mfaImpact,
    IEmailSender emailSender,
    DatabaseProbe probe,
    UserService users,
    IClock clock,
    SmtpSecretProtector smtpSecrets,
    SessionSecurityReconciler sessionSecurity,
    ILogger<SettingsAdminService> logger)
{
    public async Task<PlatformSettingsResponse> UpdatePlatformAsync(
        UpdatePlatformSettingsRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.PlatformName] = request.PlatformName.Trim(),
            [PlatformSettingKeys.PublicBaseUrl] = request.PublicBaseUrl.Trim().TrimEnd('/'),
        };

        if (request.Smtp is null || !request.Smtp.Enabled)
        {
            values[PlatformSettingKeys.SmtpEnabled] = "false";
        }
        else
        {
            values[PlatformSettingKeys.SmtpEnabled] = "true";
            values[PlatformSettingKeys.SmtpHost] = request.Smtp.Host!.Trim();
            values[PlatformSettingKeys.SmtpPort] = (request.Smtp.Port ?? 587).ToString();
            values[PlatformSettingKeys.SmtpUser] = request.Smtp.User;
            values[PlatformSettingKeys.SmtpFrom] = request.Smtp.From!.Trim();
            values[PlatformSettingKeys.SmtpUseStartTls] = request.Smtp.UseStartTls ? "true" : "false";

            // 留空表示沿用已保存的密码，避免界面上回显密钥。
            if (!string.IsNullOrWhiteSpace(request.Smtp.Password))
            {
                values[PlatformSettingKeys.SmtpPassword] = smtpSecrets.Protect(request.Smtp.Password);
            }
        }

        if (request.CertificateAlerts is { } alerts)
        {
            var recipients = NormalizeRecipients(alerts.Recipients);

            if (alerts.Enabled && recipients.Count == 0)
            {
                throw BusinessErrorException.Invalid(
                    "certificate_alert_recipients_required",
                    "启用证书提醒时至少需要一个收件邮箱。");
            }

            values[PlatformSettingKeys.CertificateAlertEnabled] = Bool(alerts.Enabled);
            values[PlatformSettingKeys.CertificateAlertRecipients] = string.Join(", ", recipients);
        }

        await store.SaveAsync(values, actorId, cancellationToken);
        await audit.WriteAsync(
            "platform.settings.updated",
            actorId,
            actorName,
            "platform",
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
                "<p>这是一封来自 Cardo 控制面板的测试邮件。</p><p>收到即表示邮件配置可用。</p>",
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

        await store.SaveAsync(values, actorId, cancellationToken);
        var after = (await store.GetAsync(cancellationToken)).Security;
        var reconciled = await sessionSecurity.ReconcileAsync(before, after, cancellationToken);

        await audit.WriteAsync(
            "platform.security.updated",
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
            [PlatformSettingKeys.OidcAccessTokenLifetimeSeconds] = request.AccessTokenLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcIdTokenLifetimeSeconds] = request.IdTokenLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcRefreshTokenLifetimeDays] = request.RefreshTokenLifetimeDays.ToString(),
            [PlatformSettingKeys.OidcAuthorizationCodeLifetimeSeconds] = request.AuthorizationCodeLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcDeviceCodeLifetimeSeconds] = request.DeviceCodeLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcDevicePollIntervalSeconds] = request.DevicePollIntervalSeconds.ToString(),
            [PlatformSettingKeys.OidcInternalTokenLifetimeSeconds] = request.InternalTokenLifetimeSeconds.ToString(),
            [PlatformSettingKeys.OidcInternalTokenGroupsLimit] = request.InternalTokenGroupsLimit.ToString(),
        };

        await store.SaveAsync(values, actorId, cancellationToken);
        await audit.WriteAsync(
            "platform.oidc.updated",
            actorId,
            actorName,
            "platform",
            null,
            null,
            ip,
            cancellationToken);

        return ToResponse((await store.GetAsync(cancellationToken)).Oidc);
    }

    public async Task<PlatformInfoResponse> GetInfoAsync(CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);
        var probeResult = await probe.TestAsync(cancellationToken);
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.1.0";

        return new PlatformInfoResponse(
            snapshot.PlatformName,
            version,
            snapshot.PublicBaseUrl,
            snapshot.InitializedAt,
            probeResult.Success ? probeResult.Version : null,
            await users.CountAsync(cancellationToken),
            clock.UtcNow,
            PlatformRuntime.UptimeSeconds);
    }

    public static PlatformSettingsResponse ToResponse(PlatformSettingsSnapshot snapshot)
        => new(
            snapshot.PlatformName,
            snapshot.PublicBaseUrl,
            new SmtpSettingsView(
                snapshot.Smtp.Enabled,
                snapshot.Smtp.Host,
                snapshot.Smtp.Port,
                snapshot.Smtp.User,
                !string.IsNullOrWhiteSpace(snapshot.Smtp.Password),
                snapshot.Smtp.From,
                snapshot.Smtp.UseStartTls),
            new CertificateAlertSettingsView(
                snapshot.CertificateAlerts.Enabled,
                snapshot.CertificateAlerts.Recipients));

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

    private static IReadOnlyList<string> NormalizeRecipients(IReadOnlyList<string>? values)
    {
        var recipients = (values ?? [])
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (recipients.Count > 20)
        {
            throw BusinessErrorException.Invalid(
                "too_many_alert_recipients",
                "证书提醒收件人最多 20 个。");
        }

        foreach (var recipient in recipients)
        {
            if (!MailAddress.TryCreate(recipient, out _))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_alert_recipient",
                    $"证书提醒收件邮箱不合法：{recipient}。");
            }
        }

        return recipients;
    }
}
