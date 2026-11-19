using Microsoft.AspNetCore.Builder;
using System.Reflection;
using System.Security.Claims;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Mc609.Platform.Email;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Mc609.Management.Endpoints;

public static class PlatformEndpoints
{
    public static void MapPlatformEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/platform");

        group.MapGet("/info", GetInfoAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.PlatformRead));
        group.MapGet("/settings", GetSettingsAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.PlatformSettingsRead));
        group.MapPut("/settings", UpdateSettingsAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.PlatformSettingsWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/email/test", SendTestEmailAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.PlatformSettingsWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetInfoAsync(
        PlatformSettingsStore store,
        DatabaseProbe probe,
        UserService users,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);
        var probeResult = await probe.TestAsync(cancellationToken);
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.1.0";

        return Results.Ok(new PlatformInfoResponse(
            snapshot.PlatformName,
            version,
            snapshot.PublicBaseUrl,
            snapshot.InitializedAt,
            probeResult.Success ? probeResult.Version : null,
            await users.CountAsync(cancellationToken),
            clock.UtcNow,
            PlatformRuntime.UptimeSeconds));
    }

    private static async Task<IResult> GetSettingsAsync(
        PlatformSettingsStore store,
        CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);
        return Results.Ok(ToResponse(snapshot));
    }

    private static async Task<IResult> UpdateSettingsAsync(
        UpdatePlatformSettingsRequest request,
        PlatformSettingsStore store,
        AuditLogWriter audit,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var errors = Validation.ValidateSettings(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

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
                values[PlatformSettingKeys.SmtpPassword] = request.Smtp.Password;
            }
        }

        var actorId = GetActorId(principal);
        await store.SaveAsync(values, actorId, cancellationToken);

        await audit.WriteAsync(
            "platform.settings.updated",
            actorId,
            principal.Identity?.Name,
            "platform",
            null,
            null,
            httpContext.GetClientIp(),
            cancellationToken);

        var snapshot = await store.GetAsync(cancellationToken);
        return Results.Ok(ToResponse(snapshot));
    }

    private static async Task<IResult> SendTestEmailAsync(
        TestEmailRequest request,
        PlatformSettingsStore store,
        IEmailSender emailSender,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var emailError = Validation.ValidateOptionalEmail(request.To);
        if (emailError is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["to"] = [emailError],
            });
        }

        var snapshot = await store.GetAsync(cancellationToken);

        try
        {
            await emailSender.SendAsync(
                snapshot.Smtp,
                request.To.Trim(),
                $"{snapshot.PlatformName} 测试邮件",
                "<p>这是一封来自统一身份认证平台的测试邮件。</p><p>收到即表示邮件配置可用。</p>",
                cancellationToken);

            return Results.Ok(new TestEmailResponse(true, null));
        }
        catch (Exception ex)
        {
            loggerFactory
                .CreateLogger("Mc609.Management.Endpoints.PlatformEndpoints")
                .LogWarning(ex, "发送测试邮件失败。");

            return Results.Ok(new TestEmailResponse(false, "发送失败，请检查邮件配置或查看服务日志。"));
        }
    }

    private static PlatformSettingsResponse ToResponse(PlatformSettingsSnapshot snapshot)
        => new(
            snapshot.PlatformName,
            snapshot.PublicBaseUrl,
            new SmtpSettingsView(
                Enabled: snapshot.Smtp.Enabled,
                Host: snapshot.Smtp.Host,
                Port: snapshot.Smtp.Port,
                User: snapshot.Smtp.User,
                HasPassword: !string.IsNullOrEmpty(snapshot.Smtp.Password),
                From: snapshot.Smtp.From,
                UseStartTls: snapshot.Smtp.UseStartTls));

    private static Guid? GetActorId(ClaimsPrincipal principal)
        => Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
