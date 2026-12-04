using System.Text.Json;
using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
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

        Console.WriteLine(
            $"{factor} 已{(enable ? "启用" : "关闭")}；撤销不满足会话 {reconciled.MfaRevokedSessions} 个。");
        return 0;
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
