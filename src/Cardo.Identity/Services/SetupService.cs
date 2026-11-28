using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>初始化向导：状态、数据库/邮件测试与首个平台管理员的原子创建。</summary>
public sealed class SetupService(
    CardoDbContext db,
    UserService users,
    RoleService roles,
    PlatformSettingsStore settingsStore,
    IInitializationState initialization,
    DatabaseProbe probe,
    IEmailSender emailSender,
    AuditEventWriter audit,
    IClock clock,
    SmtpSecretProtector smtpSecrets,
    ILogger<SetupService> logger)
{
    // "CARDOSET" 的 ASCII 十六进制，用作初始化写入的事务级 advisory lock。
    private const long SetupLockKey = 0x434152444F534554;

    public Task<bool> IsInitializedAsync(CancellationToken cancellationToken)
        => initialization.IsInitializedAsync(cancellationToken);

    public async Task<SetupStatusResponse> GetStatusAsync(
        bool includeDiagnostics,
        CancellationToken cancellationToken)
    {
        var probeResult = await probe.TestAsync(cancellationToken);
        var snapshot = await settingsStore.GetAsync(cancellationToken);

        if (!probeResult.Success)
        {
            return new SetupStatusResponse(
                Initialized: false,
                DatabaseConnected: false,
                DatabaseVersion: null,
                ConnectionTarget: includeDiagnostics ? probe.ConnectionTarget : null,
                PlatformName: string.IsNullOrWhiteSpace(snapshot.PlatformName) ? "Cardo" : snapshot.PlatformName,
                PublicBaseUrl: null,
                Error: "数据库不可用。");
        }

        if (await IsInitializedAsync(cancellationToken))
        {
            // 初始化完成后不再向匿名调用方暴露数据库版本、连接目标与平台地址。
            return new SetupStatusResponse(
                Initialized: true,
                DatabaseConnected: true,
                DatabaseVersion: null,
                ConnectionTarget: null,
                PlatformName: snapshot.PlatformName,
                PublicBaseUrl: null,
                Error: null);
        }

        // 版本与连接目标只对回环/私网来源显示，公网匿名调用只得到连接状态。
        return new SetupStatusResponse(
            Initialized: false,
            DatabaseConnected: true,
            DatabaseVersion: includeDiagnostics ? probeResult.Version : null,
            ConnectionTarget: includeDiagnostics ? probe.ConnectionTarget : null,
            PlatformName: string.IsNullOrWhiteSpace(snapshot.PlatformName) ? "Cardo" : snapshot.PlatformName,
            PublicBaseUrl: snapshot.PublicBaseUrl,
            Error: null);
    }

    public Task<TestDatabaseResponse> TestDatabaseAsync(CancellationToken cancellationToken)
        => TestDatabaseCoreAsync(cancellationToken);

    private async Task<TestDatabaseResponse> TestDatabaseCoreAsync(CancellationToken cancellationToken)
    {
        var result = await probe.TestAsync(cancellationToken);
        return new TestDatabaseResponse(result.Success, result.Success ? result.Version : null, result.Error);
    }

    public async Task<TestEmailResponse> TestEmailAsync(SmtpSettingsInput smtp, string to, CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendAsync(
                ToSmtpSettings(smtp),
                to.Trim(),
                "Cardo 测试邮件",
                "<p>这是一封来自 Cardo 的测试邮件。</p><p>收到即表示邮件配置可用。</p>",
                cancellationToken);

            return new TestEmailResponse(true, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 初始化页面需要诊断能力，但不把 SMTP 目标与异常文本回显给匿名调用方。
            logger.LogWarning(ex, "初始化测试邮件发送失败：to={To}", to);
            return new TestEmailResponse(false, "邮件发送失败，请检查 SMTP 配置。");
        }
    }

    public async Task<CompleteSetupResponse> CompleteAsync(
        CompleteSetupRequest request,
        string? ip,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // 串行化并发初始化；后到的请求必须等先到的请求提交后再判断。
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [SetupLockKey],
            cancellationToken);

        if (await IsInitializedAsync(cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw BusinessErrorException.Conflict("already_initialized", "平台已完成初始化。");
        }

        var errors = new Dictionary<string, string[]>();

        if (await users.UserNameExistsAsync(request.UserName, cancellationToken))
        {
            errors["userName"] = ["该登录名已被使用。"];
        }

        if (!string.IsNullOrWhiteSpace(request.Email)
            && await users.EmailExistsAsync(request.Email, cancellationToken))
        {
            errors["email"] = ["该邮箱已被使用。"];
        }

        if (errors.Count > 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new SetupValidationException(errors);
        }

        var user = await users.CreateAsync(
            request.UserName,
            request.Email,
            request.DisplayName ?? string.Empty,
            request.Password,
            cancellationToken);

        await roles.AssignBuiltinRoleAsync(user.Id, CardoRoles.PlatformAdmin, cancellationToken);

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
            if (!string.IsNullOrEmpty(smtp.Password))
            {
                values[PlatformSettingKeys.SmtpPassword] = smtpSecrets.Protect(smtp.Password);
            }

            values[PlatformSettingKeys.SmtpFrom] = smtp.From!.Trim();
            values[PlatformSettingKeys.SmtpUseStartTls] = smtp.UseStartTls ? "true" : "false";
        }

        await settingsStore.SaveAsync(values, user.Id, cancellationToken);

        await audit.WriteAsync(
            "platform.initialized",
            user.Id,
            user.UserName,
            "platform",
            null,
            null,
            ip,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new CompleteSetupResponse(user.Id, user.UserName, user.DisplayName);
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
}

/// <summary>初始化事务内的字段级校验失败。</summary>
public sealed class SetupValidationException(Dictionary<string, string[]> errors) : Exception("初始化校验失败。")
{
    public Dictionary<string, string[]> Errors { get; } = errors;
}
