using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Services;

/// <summary>
/// IdP 初始化：创建首个平台管理员、签名密钥、面板 OIDC 客户端与 IdP 设置。
/// 初始化判定只依赖身份库；控制面初始化由 Control Plane 自己负责。
/// </summary>
public sealed class IdpSetupService(
    IdpDbContext db,
    UserService users,
    RoleService roles,
    IdpSettingsStore settingsStore,
    IIdpInitializationState initialization,
    DatabaseProbe probe,
    IEmailSender emailSender,
    IdpAuditEventWriter audit,
    SigningKeyService signingKeys,
    IClock clock,
    SmtpSecretProtector smtpSecrets,
    IOptions<IdpOptions> idpOptions,
    ILogger<IdpSetupService> logger)
{
    // "CARDOSET" 的 ASCII 十六进制，用作初始化写入的事务级 advisory lock。
    private const long SetupLockKey = 0x434152444F534554;

    public Task<bool> IsInitializedAsync(CancellationToken cancellationToken)
        => initialization.IsInitializedAsync(cancellationToken);

    public async Task<IdpSetupStatusResponse> GetStatusAsync(
        bool includeDiagnostics,
        CancellationToken cancellationToken)
    {
        var probeResult = await probe.TestAsync(cancellationToken);
        var snapshot = await settingsStore.GetAsync(cancellationToken);

        if (!probeResult.Success)
        {
            return new IdpSetupStatusResponse(
                Initialized: false,
                DatabaseConnected: false,
                DatabaseVersion: null,
                ConnectionTarget: includeDiagnostics ? probe.ConnectionTarget : null,
                PlatformName: string.IsNullOrWhiteSpace(snapshot.PlatformName) ? "Cardo" : snapshot.PlatformName,
                Issuer: snapshot.Issuer,
                Error: "数据库不可用。");
        }

        if (await IsInitializedAsync(cancellationToken))
        {
            return new IdpSetupStatusResponse(
                Initialized: true,
                DatabaseConnected: true,
                DatabaseVersion: null,
                ConnectionTarget: null,
                PlatformName: snapshot.PlatformName,
                Issuer: snapshot.Issuer,
                Error: null);
        }

        return new IdpSetupStatusResponse(
            Initialized: false,
            DatabaseConnected: true,
            DatabaseVersion: includeDiagnostics ? probeResult.Version : null,
            ConnectionTarget: includeDiagnostics ? probe.ConnectionTarget : null,
            PlatformName: string.IsNullOrWhiteSpace(snapshot.PlatformName) ? "Cardo" : snapshot.PlatformName,
            Issuer: snapshot.Issuer,
            Error: null);
    }

    public Task<TestDatabaseResponse> TestDatabaseAsync(CancellationToken cancellationToken)
        => TestDatabaseCoreAsync(cancellationToken);

    private async Task<TestDatabaseResponse> TestDatabaseCoreAsync(CancellationToken cancellationToken)
    {
        var result = await probe.TestAsync(cancellationToken);
        return new TestDatabaseResponse(result.Success, result.Success ? result.Version : null, result.Error);
    }

    public async Task<TestEmailResponse> TestEmailAsync(
        SmtpSettingsInput smtp,
        string to,
        CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendAsync(
                ToSmtpSettings(smtp),
                to.Trim(),
                "Cardo 测试邮件",
                "<p>这是一封来自 Cardo 身份服务的测试邮件。</p><p>收到即表示邮件配置可用。</p>",
                cancellationToken);

            return new TestEmailResponse(true, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "初始化测试邮件发送失败：to={To}", to);
            return new TestEmailResponse(false, "邮件发送失败，请检查 SMTP 配置。");
        }
    }

    public async Task<IdpSetupCompleteResponse> CompleteAsync(
        IdpSetupCompleteRequest request,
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
            throw BusinessErrorException.Conflict("already_initialized", "身份服务已完成初始化。");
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

        // 初始化即生成第一把签名密钥，避免首次登录时再走惰性创建。
        await signingKeys.GetActiveAsync(cancellationToken);
        await EnsurePanelClientAsync(user.Id, cancellationToken);

        var values = new Dictionary<string, string?>
        {
            [IdpSettingKeys.PlatformName] = request.PlatformName.Trim(),
            [IdpSettingKeys.InitializedAt] = clock.UtcNow.ToString("O"),
        };

        if (request.Smtp is { Enabled: true } smtp)
        {
            values[IdpSettingKeys.SmtpEnabled] = "true";
            values[IdpSettingKeys.SmtpHost] = smtp.Host!.Trim();
            values[IdpSettingKeys.SmtpPort] = (smtp.Port ?? 587).ToString();
            values[IdpSettingKeys.SmtpUser] = smtp.User;
            if (!string.IsNullOrEmpty(smtp.Password))
            {
                values[IdpSettingKeys.SmtpPassword] = smtpSecrets.Protect(smtp.Password);
            }

            values[IdpSettingKeys.SmtpFrom] = smtp.From!.Trim();
            values[IdpSettingKeys.SmtpUseStartTls] = smtp.UseStartTls ? "true" : "false";
        }

        await settingsStore.SaveAsync(values, user.Id, cancellationToken);

        await audit.WriteAsync(
            "identity.initialized",
            user.Id,
            user.UserName,
            "identity",
            null,
            null,
            ip,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new IdpSetupCompleteResponse(user.Id, user.UserName, user.DisplayName);
    }

    /// <summary>
    /// 创建/补齐控制面板 OIDC 客户端。密钥来自部署配置，库里只存哈希；
    /// 客户端固定为 preauthorized + web，避免首方面板每次登录都走同意页。
    /// </summary>
    private async Task EnsurePanelClientAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var panel = idpOptions.Value.Panel;

        if (string.IsNullOrWhiteSpace(panel.ClientId)
            || string.IsNullOrWhiteSpace(panel.ClientSecret)
            || string.IsNullOrWhiteSpace(panel.RedirectUri))
        {
            throw new InvalidOperationException(
                "Idp:Panel 配置不完整：ClientId、ClientSecret、RedirectUri 均为必填。");
        }

        var existing = await db.OidcClients
            .Include(x => x.RedirectUris)
            .Include(x => x.Secrets)
            .Include(x => x.AllowedScopes)
            .FirstOrDefaultAsync(x => x.ClientId == panel.ClientId, cancellationToken);

        if (existing is not null)
        {
            return;
        }

        var now = clock.UtcNow;
        var client = new OidcClient
        {
            Id = Guid.CreateVersion7(),
            ClientId = panel.ClientId,
            DisplayName = "Cardo Control Plane",
            Description = "Cardo 控制面板；首方 OIDC 客户端，由初始化向导创建。",
            Type = OidcClientTypes.Web,
            Enabled = true,
            ConsentMode = OidcConsentModes.Preauthorized,
            AllowOfflineAccess = true,
            CreatedAt = now,
            UpdatedAt = now,
        };

        client.RedirectUris.Add(new OidcClientRedirectUri
        {
            Id = Guid.CreateVersion7(),
            Uri = panel.RedirectUri.Trim(),
            Kind = OidcRedirectUriKinds.Redirect,
            CreatedAt = now,
        });

        if (!string.IsNullOrWhiteSpace(panel.PostLogoutRedirectUri))
        {
            client.RedirectUris.Add(new OidcClientRedirectUri
            {
                Id = Guid.CreateVersion7(),
                Uri = panel.PostLogoutRedirectUri.Trim(),
                Kind = OidcRedirectUriKinds.PostLogout,
                CreatedAt = now,
            });
        }

        client.Secrets.Add(new OidcClientSecret
        {
            Id = Guid.CreateVersion7(),
            SecretHash = SecureTokens.Hash(panel.ClientSecret),
            Hint = panel.ClientSecret[..Math.Min(16, panel.ClientSecret.Length)],
            CreatedAt = now,
            CreatedBy = actorId,
        });

        var scopeNames = new[] { CardoScopes.OpenId, CardoScopes.Profile, CardoScopes.Email, CardoScopes.OfflineAccess, CardoScopes.Panel };
        var scopes = await db.OidcScopes
            .Where(x => scopeNames.Contains(x.Name))
            .ToListAsync(cancellationToken);

        foreach (var scope in scopes)
        {
            client.AllowedScopes.Add(new OidcClientAllowedScope
            {
                ClientId = client.Id,
                ScopeId = scope.Id,
                CreatedAt = now,
            });
        }

        db.OidcClients.Add(client);
        await db.SaveChangesAsync(cancellationToken);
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
