using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cardo.Data;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Cli;

/// <summary>控制面主机上的 break-glass 命令。所有操作均写审计，不提供远程入口。</summary>
public static class CliCommands
{
    public static async Task<int> CreateUserAsync(IServiceProvider services, CliOptions options)
    {
        var name = Require(options, "user");
        var password = Require(options, "password");
        var display = options.Get("display") ?? name;
        var roles = (options.Get("role") ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var db = services.GetRequiredService<IdpDbContext>();
        var users = services.GetRequiredService<UserService>();
        var audit = services.GetRequiredService<IdpAuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var cancellationToken = CancellationToken.None;

        if (await users.FindByUserNameAsync(name, cancellationToken) is not null)
        {
            throw new InvalidOperationException($"用户已存在：{name}");
        }

        var user = await users.CreateAsync(name, null, display, password, cancellationToken);
        var assigned = new List<string>();
        foreach (var role in roles)
        {
            var normalized = RoleService.Normalize(role);
            var row = await db.Roles.FirstOrDefaultAsync(
                x => x.NormalizedName == normalized,
                cancellationToken)
                ?? throw new InvalidOperationException($"找不到角色：{role}");

            db.RoleAssignments.Add(new RoleAssignment
            {
                Id = Guid.CreateVersion7(),
                RoleId = row.Id,
                UserId = user.Id,
                CreatedAt = clock.UtcNow,
            });
            assigned.Add(row.Name);
        }

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "user.created",
            null,
            "cardo-cli",
            "user",
            user.Id.ToString(),
            JsonSerializer.Serialize(new { user.UserName, roles = assigned, source = "cli" }),
            null,
            cancellationToken,
            actorType: "system");

        Console.WriteLine($"已创建用户 {user.UserName}；角色：{(assigned.Count == 0 ? "无" : string.Join(',', assigned))}");
        return 0;
    }

    public static async Task<int> ResetMfaAsync(IServiceProvider services, CliOptions options)
    {
        var name = Require(options, "user");
        var db = services.GetRequiredService<IdpDbContext>();
        var users = services.GetRequiredService<UserService>();
        var sessions = services.GetRequiredService<SessionStore>();
        var revocations = services.GetRequiredService<TokenRevocationStore>();
        var settingsStore = services.GetRequiredService<IdpSettingsStore>();
        var audit = services.GetRequiredService<IdpAuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var cancellationToken = CancellationToken.None;

        var user = await users.FindByUserNameAsync(name, cancellationToken)
                   ?? throw new InvalidOperationException($"找不到用户：{name}");

        var mfa = (await settingsStore.GetAsync(cancellationToken)).Security.Mfa;
        if (mfa.Policy != MfaPolicies.Disabled && !MfaPolicy.CanSatisfyByEnrollment(mfa))
        {
            throw new InvalidOperationException(
                "平台没有可用的 MFA 绑定方式，重置后用户将无法重新绑定；请先启用验证器或通行密钥。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var totp = await db.Credentials
            .Where(x => x.UserId == user.Id && x.Type == CredentialTypes.Totp)
            .ToListAsync(cancellationToken);
        db.Credentials.RemoveRange(totp);

        var passkeys = await db.Passkeys.Where(x => x.UserId == user.Id).ToListAsync(cancellationToken);
        db.Passkeys.RemoveRange(passkeys);

        var codes = await db.MfaRecoveryCodes.Where(x => x.UserId == user.Id).ToListAsync(cancellationToken);
        db.MfaRecoveryCodes.RemoveRange(codes);

        user.MfaFailedCount = 0;
        user.MfaLockedUntil = null;
        if (mfa.Policy != MfaPolicies.Disabled)
        {
            // 与面板重置一致：重置后强制重新绑定。
            user.MfaRequired = true;
        }

        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await sessions.RevokeAllAsync(user.Id, null, cancellationToken, transaction.AsNpgsql());
        await revocations.RevokeByUserAsync(user.Id, cancellationToken, transaction.AsNpgsql());
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "user.mfa.reset",
            null,
            "cardo-cli",
            "user",
            user.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                source = "cli",
                totpRemoved = totp.Count,
                passkeysRemoved = passkeys.Count,
                recoveryCodesRemoved = codes.Count,
            }),
            null,
            cancellationToken,
            actorType: "system");

        Console.WriteLine(
            $"已重置 {user.UserName} 的 MFA：TOTP {totp.Count}、Passkey {passkeys.Count}、恢复码 {codes.Count}，会话已全部撤销。");
        return 0;
    }

    public static async Task<int> UnlockAsync(IServiceProvider services, CliOptions options)
    {
        var name = Require(options, "user");
        var db = services.GetRequiredService<IdpDbContext>();
        var users = services.GetRequiredService<UserService>();
        var audit = services.GetRequiredService<IdpAuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var cancellationToken = CancellationToken.None;

        var user = await users.FindByUserNameAsync(name, cancellationToken)
                   ?? throw new InvalidOperationException($"找不到用户：{name}");

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.MfaFailedCount = 0;
        user.MfaLockedUntil = null;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "user.unlocked",
            null,
            "cardo-cli",
            "user",
            user.Id.ToString(),
            """{"source":"cli"}""",
            null,
            cancellationToken,
            actorType: "system");

        Console.WriteLine($"已解除 {user.UserName} 的登录与 MFA 锁定。");
        return 0;
    }

    public static async Task<int> SecurityMfaAsync(IServiceProvider services, CliOptions options)
    {
        var disable = options.Get("disable");
        var enableValue = options.Get("enable");
        var enable = enableValue is not null;
        if (enable == (disable is not null))
        {
            throw new CliUsageException(CliOptions.Usage);
        }

        var factor = (disable ?? enableValue ?? options.Get("factor") ?? string.Empty).ToLowerInvariant();
        if (factor is not ("totp" or "passkey"))
        {
            throw new CliUsageException("因子只能是 totp 或 passkey。");
        }

        var reason = Require(options, "reason").Trim();
        if (reason.Length < 4)
        {
            throw new CliUsageException("--reason 至少需要 4 个字符，用于审计。");
        }

        if (!enable && !options.Has("force"))        {
            throw new CliUsageException("关闭因子必须同时提供 --force。");
        }

        var store = services.GetRequiredService<IdpSettingsStore>();
        var impact = services.GetRequiredService<MfaImpactService>();
        var reconciler = services.GetRequiredService<SessionSecurityReconciler>();
        var audit = services.GetRequiredService<IdpAuditEventWriter>();
        var cancellationToken = CancellationToken.None;

        var before = (await store.GetAsync(cancellationToken)).Security;
        var mfaAfter = new MfaSettings
        {
            Policy = before.Mfa.Policy,
            PasskeySatisfiesMfa = before.Mfa.PasskeySatisfiesMfa,
            TotpEnabled = factor == "totp" ? enable : before.Mfa.TotpEnabled,
            PasskeyEnabled = factor == "passkey" ? enable : before.Mfa.PasskeyEnabled,
        };

        var affected = await impact.FindAffectedAsync(before.Mfa, mfaAfter, null, cancellationToken);

        await audit.WriteAsync(
            "security.mfa.impact_checked",
            null,
            "cardo-cli",
            "platform",
            null,
            JsonSerializer.Serialize(new
            {
                factor,
                enabled = enable,
                affected = affected.Count,
                users = affected.Take(20).ToArray(),
            }),
            null,
            cancellationToken,
            actorType: "system",
            result: affected.Count == 0 ? "success" : "rejected");

        if (affected.Count > 0)
        {
            Console.WriteLine($"受影响用户 {affected.Count} 个：{string.Join("、", affected.Take(20))}");
        }

        var after = new SecuritySettings
        {
            Registration = before.Registration,
            Password = before.Password,
            Mfa = mfaAfter,
            Lockout = before.Lockout,
            Session = before.Session,
        };

        var key = factor == "totp"
            ? PlatformSettingKeys.MfaTotpEnabled
            : PlatformSettingKeys.MfaPasskeyEnabled;

        await store.SaveAsync(
            new Dictionary<string, string?> { [key] = enable ? "true" : "false" },
            null,
            cancellationToken);

        var reconciled = await reconciler.ReconcileAsync(before, after, cancellationToken);

        await audit.WriteAsync(
            "security.mfa.forced",
            null,
            "cardo-cli",
            "platform",
            null,
            JsonSerializer.Serialize(new
            {
                factor,
                enabled = enable,
                reason,
                affectedUsers = affected.Take(20).ToArray(),
                revokedSessions = reconciled.MfaRevokedSessions,
            }),
            null,
            cancellationToken,
            actorType: "system");

        await InvalidateAuthStateAsync(services, "settings", cancellationToken: cancellationToken);

        Console.WriteLine(
            $"{factor} 已{(enable ? "启用" : "关闭")}；撤销不满足会话 {reconciled.MfaRevokedSessions} 个。");
        return 0;
    }

    /// <summary>本机修复面板 OIDC 客户端：强制按 Host 配置恢复密钥与系统客户端属性。</summary>
    public static async Task<int> RepairPanelClientAsync(IServiceProvider services, CliOptions options)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var clientId = configuration["Panel:Oidc:ClientId"]
                       ?? Environment.GetEnvironmentVariable("Panel__Oidc__ClientId");
        var clientSecret = configuration["Panel:Oidc:ClientSecret"]
                           ?? Environment.GetEnvironmentVariable("Panel__Oidc__ClientSecret");
        var publicBaseUrlRaw = configuration["Panel:PublicBaseUrl"]
                               ?? Environment.GetEnvironmentVariable("Panel__PublicBaseUrl");

        if (string.IsNullOrWhiteSpace(clientId)
            || string.IsNullOrWhiteSpace(clientSecret)
            || string.IsNullOrWhiteSpace(publicBaseUrlRaw))
        {
            throw new InvalidOperationException(
                "缺少 Panel__Oidc__ClientId、Panel__Oidc__ClientSecret 或 Panel__PublicBaseUrl。");
        }

        var publicBaseUrl = CardoUrl.RequireOrigin(publicBaseUrlRaw, "Panel:PublicBaseUrl");
        var panelClients = services.GetRequiredService<IdpPanelClientService>();
        var audit = services.GetRequiredService<IdpAuditEventWriter>();
        var cancellationToken = CancellationToken.None;

        var result = await panelClients.EnsureAsync(
            new PanelClientRegistration(clientId, clientSecret, publicBaseUrl),
            actorId: null,
            allowSecretUpdate: true,
            cancellationToken);

        await audit.WriteAsync(
            "oidc.client.panel.repaired",
            null,
            "cardo-cli",
            "oidc_client",
            clientId,
            JsonSerializer.Serialize(new
            {
                source = "cli",
                created = result.Created,
                secretMatched = result.SecretMatched,
            }),
            null,
            cancellationToken,
            actorType: "system");

        await InvalidateAuthStateAsync(
            services,
            "client",
            clientId: clientId,
            cancellationToken: cancellationToken);

        Console.WriteLine(
            $"面板客户端 {clientId} 已恢复（{(result.Created ? "新建" : "更新")}，密钥{(result.SecretMatched ? "一致" : "已重置")}）。");
        return 0;
    }

    /// <summary>IdP 已初始化但控制面未初始化时的本机恢复入口；不接受网络匿名调用。</summary>
    public static async Task<int> RecoverSetupAsync(IServiceProvider services, CliOptions options)
    {
        var db = services.GetRequiredService<CardoDbContext>();
        var settings = services.GetRequiredService<PlatformSettingsStore>();
        var idpState = services.GetRequiredService<IIdpInitializationState>();
        var hasher = services.GetRequiredService<Argon2PasswordHasher>();
        var audit = services.GetRequiredService<AuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var cancellationToken = CancellationToken.None;

        if (!await idpState.IsInitializedAsync(cancellationToken))
        {
            throw new InvalidOperationException("身份服务尚未初始化，不能执行 recover-setup；请先完成初始化向导。");
        }

        var platformName = options.Get("platform-name")
                           ?? configuration["Platform:Name"]
                           ?? "Cardo";
        platformName = platformName.Trim();
        if (platformName.Length is < 1 or > CardoLimits.PlatformNameMaxLength)
        {
            throw new InvalidOperationException("平台名称长度不合法。");
        }

        var publicBaseUrl = CardoUrl.RequireOrigin(
            configuration["Panel:PublicBaseUrl"] ?? Environment.GetEnvironmentVariable("Panel__PublicBaseUrl"),
            "Panel:PublicBaseUrl");

        string? providedPassword = null;
        if (options.Has("stdin"))
        {
            providedPassword = Console.In.ReadLine();
            if (string.IsNullOrWhiteSpace(providedPassword) || providedPassword.Length < 12)
            {
                throw new InvalidOperationException("从标准输入读取的本地恢复口令不能少于 12 个字符。");
            }
        }

        var generated = providedPassword is null ? SecureTokens.Create(24) : null;
        var password = providedPassword ?? generated!;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtext('cardo.control.setup'))",
            cancellationToken);

        if (await db.PlatformSettings
                .AsNoTracking()
                .AnyAsync(x => x.Key == PlatformSettingKeys.InitializedAt, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new InvalidOperationException("控制面已完成初始化，不需要执行 recover-setup。");
        }

        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.PlatformName] = platformName,
            [PlatformSettingKeys.PublicBaseUrl] = publicBaseUrl,
            [PlatformSettingKeys.InitializedAt] = clock.UtcNow.ToString("O"),
        };

        await settings.SaveAsync(values, null, cancellationToken);

        var row = await db.BreakGlassCredentials.FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);
        if (row is null)
        {
            row = new BreakGlassCredential { Id = 1 };
            db.BreakGlassCredentials.Add(row);
        }

        row.PasswordHash = hasher.Hash(password);
        row.Enabled = true;
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedBy = null;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "platform.recovered",
            null,
            "cardo-cli",
            "platform",
            null,
            JsonSerializer.Serialize(new { source = "cli", idp_initialized = true }),
            null,
            cancellationToken,
            actorType: "system");

        await transaction.CommitAsync(cancellationToken);

        Console.WriteLine("控制面初始化状态已恢复，本地恢复口令已写入并启用。");
        if (generated is not null)
        {
            Console.WriteLine($"本地恢复口令（只显示一次，请立即保存）：{generated}");
        }

        return 0;
    }

    /// <summary>本机轮换/禁用/启用 break-glass 口令。</summary>
    public static async Task<int> BreakGlassAsync(IServiceProvider services, CliOptions options)
    {
        var action = options.Action;
        if (action is not ("rotate" or "disable" or "enable"))
        {
            throw new CliUsageException(CliOptions.Usage);
        }

        var db = services.GetRequiredService<CardoDbContext>();
        var hasher = services.GetRequiredService<Argon2PasswordHasher>();
        var audit = services.GetRequiredService<AuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var cancellationToken = CancellationToken.None;

        if (action == "rotate")
        {
            string? providedPassword = null;
            if (options.Has("stdin"))
            {
                providedPassword = Console.In.ReadLine();
                if (string.IsNullOrWhiteSpace(providedPassword) || providedPassword.Length < 12)
                {
                    throw new InvalidOperationException("从标准输入读取的本地恢复口令不能少于 12 个字符。");
                }
            }

            var generated = providedPassword is null ? SecureTokens.Create(24) : null;
            var password = providedPassword ?? generated!;

            var row = await db.BreakGlassCredentials.FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);
            if (row is null)
            {
                row = new BreakGlassCredential { Id = 1 };
                db.BreakGlassCredentials.Add(row);
            }

            row.PasswordHash = hasher.Hash(password);
            row.Enabled = true;
            row.UpdatedAt = clock.UtcNow;
            row.UpdatedBy = null;
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "platform.breakglass.rotated",
                null,
                "cardo-cli",
                "platform",
                "break-glass",
                JsonSerializer.Serialize(new { source = "cli", generated = generated is not null }),
                null,
                cancellationToken,
                actorType: "system");

            Console.WriteLine("本地恢复口令已轮换并启用。");
            if (generated is not null)
            {
                Console.WriteLine($"新的本地恢复口令（只显示一次，请立即保存）：{generated}");
            }

            return 0;
        }

        var existing = await db.BreakGlassCredentials.FirstOrDefaultAsync(x => x.Id == 1, cancellationToken)
                       ?? throw new InvalidOperationException("本地恢复口令尚未初始化。");
        existing.Enabled = action == "enable";
        existing.UpdatedAt = clock.UtcNow;
        existing.UpdatedBy = null;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            action == "enable" ? "platform.breakglass.enabled" : "platform.breakglass.disabled",
            null,
            "cardo-cli",
            "platform",
            "break-glass",
            """{"source":"cli"}""",
            null,
            cancellationToken,
            actorType: "system");

        Console.WriteLine($"本地恢复口令已{(existing.Enabled ? "启用" : "禁用")}。");
        return 0;
    }

    private static async Task InvalidateAuthStateAsync(
        IServiceProvider services,
        string scope,
        Guid? userId = null,
        string? clientId = null,
        CancellationToken cancellationToken = default)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var baseUrlRaw = configuration["Idp:InternalUrl"];
        if (string.IsNullOrWhiteSpace(baseUrlRaw))
        {
            baseUrlRaw = configuration["Idp:Issuer"];
        }

        var token = configuration["Idp:InternalApiToken"];
        if (string.IsNullOrWhiteSpace(baseUrlRaw) || string.IsNullOrWhiteSpace(token))
        {
            Console.Error.WriteLine("警告：缺少 Idp__InternalUrl/Idp__Issuer 或 Idp__InternalApiToken，无法通知运行中的 IdP 失效缓存。");
            return;
        }

        try
        {
            var baseUrl = CardoUrl.RequireOrigin(baseUrlRaw, "Idp:InternalUrl");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                baseUrl + "/api/internal/auth-state/invalidate")
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { scope, user_id = userId, client_id = clientId }),
                    Encoding.UTF8,
                    "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                Console.Error.WriteLine(
                    $"警告：IdP 认证状态缓存失效返回 {(int)response.StatusCode}；若 IdP 正在运行，请重启 IdP。");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.Error.WriteLine($"警告：无法通知 IdP 失效缓存（{ex.Message}）；若 IdP 正在运行，请重启 IdP。");
        }
    }

    private static string Require(CliOptions options, string name)
    {
        var value = options.Get(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new CliUsageException($"缺少 --{name}。\n\n{CliOptions.Usage}");
        }

        return value;
    }
}
