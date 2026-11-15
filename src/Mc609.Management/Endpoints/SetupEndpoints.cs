using Microsoft.AspNetCore.Builder;
using Mc609.Data;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Mc609.Platform.Email;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Management.Endpoints;

public static class SetupEndpoints
{
    public static void MapSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/setup");

        group.MapGet("/status", GetStatusAsync);
        group.MapPost("/test-database", TestDatabaseAsync);
        group.MapPost("/test-email", TestEmailAsync);
        group.MapPost("/complete", CompleteAsync);
    }

    private static async Task<IResult> TestEmailAsync(
        SetupTestEmailRequest request,
        IEmailSender emailSender,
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

        var smtpError = Validation.ValidateSmtpInput(request.Smtp);
        if (smtpError is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["smtp.host"] = [smtpError],
            });
        }

        try
        {
            await emailSender.SendAsync(
                ToSmtpSettings(request.Smtp),
                request.To.Trim(),
                "MC609 测试邮件",
                "<p>这是一封来自统一身份认证平台的测试邮件。</p><p>收到即表示邮件配置可用。</p>",
                cancellationToken);

            return Results.Ok(new TestEmailResponse(true, null));
        }
        catch (Exception ex)
        {
            return Results.Ok(new TestEmailResponse(false, ex.Message));
        }
    }

    private static SmtpSettings ToSmtpSettings(SmtpSettingsInput smtp)
        => new()
        {
            Enabled = smtp.Enabled,
            Host = smtp.Host?.Trim(),
            Port = smtp.Port ?? 587,
            User = smtp.User,
            Password = smtp.Password,
            From = smtp.From?.Trim(),
            UseStartTls = smtp.UseStartTls,
        };

    private static async Task<IResult> GetStatusAsync(
        PlatformSettingsStore store,
        DatabaseProbe probe,
        CancellationToken cancellationToken)
    {
        var probeResult = await probe.TestAsync(cancellationToken);

        if (!probeResult.Success)
        {
            return Results.Ok(new SetupStatusResponse(
                Initialized: false,
                DatabaseConnected: false,
                DatabaseVersion: null,
                ConnectionTarget: probe.ConnectionTarget,
                PlatformName: "MC609",
                PublicBaseUrl: null,
                Error: probeResult.Error));
        }

        var snapshot = await store.GetAsync(cancellationToken);

        return Results.Ok(new SetupStatusResponse(
            snapshot.IsInitialized,
            DatabaseConnected: true,
            DatabaseVersion: probeResult.Version,
            ConnectionTarget: probe.ConnectionTarget,
            PlatformName: snapshot.PlatformName,
            PublicBaseUrl: snapshot.PublicBaseUrl,
            Error: null));
    }

    private static async Task<IResult> TestDatabaseAsync(DatabaseProbe probe, CancellationToken cancellationToken)
    {
        var result = await probe.TestAsync(cancellationToken);
        return Results.Ok(new TestDatabaseResponse(result.Success, result.Version, result.Error));
    }

    private static async Task<IResult> CompleteAsync(
        CompleteSetupRequest request,
        Mc609DbContext db,
        UserService users,
        RoleService roles,
        PlatformSettingsStore store,
        DatabaseProbe probe,
        AuditLogWriter audit,
        IClock clock,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var errors = Validation.ValidateSetup(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var snapshot = await store.GetAsync(cancellationToken);
        if (snapshot.IsInitialized)
        {
            return Results.Conflict(new ApiError("already_initialized", "平台已完成初始化。"));
        }

        var probeResult = await probe.TestAsync(cancellationToken);
        if (!probeResult.Success)
        {
            return Results.Json(
                new ApiError("database_unavailable", probeResult.Error ?? "数据库不可用。"),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if (await users.UserNameExistsAsync(request.UserName, cancellationToken))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["userName"] = ["该登录名已被使用。"],
            });
        }

        if (!string.IsNullOrWhiteSpace(request.Email) && await users.EmailExistsAsync(request.Email, cancellationToken))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = ["该邮箱已被使用。"],
            });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (await db.Users.AnyAsync(cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return Results.Conflict(new ApiError("already_initialized", "平台已完成初始化。"));
        }

        var user = await users.CreateAsync(
            request.UserName,
            request.Email,
            request.DisplayName ?? string.Empty,
            request.Password,
            cancellationToken);

        await roles.AssignBuiltinRoleAsync(user.Id, Mc609.Shared.Mc609Roles.PlatformAdmin, cancellationToken);

        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.PlatformName] = request.PlatformName.Trim(),
            [PlatformSettingKeys.PublicBaseUrl] = request.PublicBaseUrl.Trim().TrimEnd('/'),
            [PlatformSettingKeys.InitializedAt] = clock.UtcNow.ToString("O"),
        };

        if (request.Smtp is { Enabled: true } smtp)
        {
            values[PlatformSettingKeys.SmtpEnabled] = "true";
            values[PlatformSettingKeys.SmtpHost] = smtp.Host!.Trim();
            values[PlatformSettingKeys.SmtpPort] = (smtp.Port ?? 587).ToString();
            values[PlatformSettingKeys.SmtpUser] = smtp.User;
            values[PlatformSettingKeys.SmtpPassword] = smtp.Password;
            values[PlatformSettingKeys.SmtpFrom] = smtp.From!.Trim();
            values[PlatformSettingKeys.SmtpUseStartTls] = smtp.UseStartTls ? "true" : "false";
        }

        await store.SaveAsync(values, user.Id, cancellationToken);

        await audit.WriteAsync(
            "platform.initialized",
            user.Id,
            user.UserName,
            "platform",
            null,
            null,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return Results.Ok(new CompleteSetupResponse(user.Id, user.UserName, user.DisplayName));
    }
}
