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
    // “MC609SET”的 ASCII 十六进制，用作初始化写入的事务级 advisory lock。
    private const long SetupLockKey = 0x4D43363039534554;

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
        Mc609DbContext db,
        IEmailSender emailSender,
        CancellationToken cancellationToken)
    {
        if (await IsInitializedAsync(db, cancellationToken))
        {
            return Results.NotFound();
        }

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

        if (snapshot.IsInitialized)
        {
            // 初始化完成后不再向匿名调用方暴露数据库版本、连接目标与平台地址。
            return Results.Ok(new SetupStatusResponse(
                Initialized: true,
                DatabaseConnected: true,
                DatabaseVersion: null,
                ConnectionTarget: null,
                PlatformName: snapshot.PlatformName,
                PublicBaseUrl: null,
                Error: null));
        }

        return Results.Ok(new SetupStatusResponse(
            Initialized: false,
            DatabaseConnected: true,
            DatabaseVersion: probeResult.Version,
            ConnectionTarget: probe.ConnectionTarget,
            PlatformName: snapshot.PlatformName,
            PublicBaseUrl: snapshot.PublicBaseUrl,
            Error: null));
    }

    private static async Task<IResult> TestDatabaseAsync(
        Mc609DbContext db,
        DatabaseProbe probe,
        CancellationToken cancellationToken)
    {
        if (await IsInitializedAsync(db, cancellationToken))
        {
            return Results.NotFound();
        }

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

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // 串行化并发初始化；后到的请求必须等先到的请求提交后再判断。
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            new object[] { SetupLockKey },
            cancellationToken);

        if (await db.Users.AnyAsync(cancellationToken)
            || await db.PlatformSettings.AnyAsync(
                x => x.Key == PlatformSettingKeys.InitializedAt,
                cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return Results.Conflict(new ApiError("already_initialized", "平台已完成初始化。"));
        }

        if (await users.UserNameExistsAsync(request.UserName, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["userName"] = ["该登录名已被使用。"],
            });
        }

        if (!string.IsNullOrWhiteSpace(request.Email) && await users.EmailExistsAsync(request.Email, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = ["该邮箱已被使用。"],
            });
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
            httpContext.GetClientIp(),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return Results.Ok(new CompleteSetupResponse(user.Id, user.UserName, user.DisplayName));
    }

    private static Task<bool> IsInitializedAsync(Mc609DbContext db, CancellationToken cancellationToken)
        => db.PlatformSettings.AnyAsync(
            x => x.Key == PlatformSettingKeys.InitializedAt,
            cancellationToken);
}
