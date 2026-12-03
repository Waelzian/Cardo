using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

public sealed class UserService(CardoDbContext db, Argon2PasswordHasher hasher, IClock clock)
{
    public static string Normalize(string value) => value.Trim().ToUpperInvariant();

    public Task<bool> AnyAsync(CancellationToken cancellationToken)
        => db.Users.AnyAsync(cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken)
        => db.Users.CountAsync(cancellationToken);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
        => db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<User?> FindByUserNameAsync(string userName, CancellationToken cancellationToken)
    {
        var normalized = Normalize(userName);
        return db.Users.FirstOrDefaultAsync(x => x.NormalizedUserName == normalized, cancellationToken);
    }

    public Task<bool> UserNameExistsAsync(string userName, CancellationToken cancellationToken)
    {
        var normalized = Normalize(userName);
        return db.Users.AnyAsync(x => x.NormalizedUserName == normalized, cancellationToken);
    }

    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = Normalize(email);
        return db.Users.AnyAsync(x => x.NormalizedEmail == normalized, cancellationToken);
    }

    /// <summary>创建已激活用户（初始化向导、管理员直接建号）。</summary>
    public Task<User> CreateAsync(
        string userName,
        string? email,
        string displayName,
        string password,
        CancellationToken cancellationToken)
        => CreateInternalAsync(
            userName,
            email,
            displayName,
            password,
            UserStatuses.Active,
            markEmailVerified: true,
            cancellationToken);

    /// <summary>
    /// 创建待激活用户。邀请建号不需要密码；自助注册带密码，但要等邮箱验证后激活。
    /// </summary>
    public Task<User> CreatePendingAsync(
        string userName,
        string? email,
        string displayName,
        string? password,
        CancellationToken cancellationToken)
        => CreateInternalAsync(
            userName,
            email,
            displayName,
            password,
            UserStatuses.Pending,
            markEmailVerified: false,
            cancellationToken);

    private async Task<User> CreateInternalAsync(
        string userName,
        string? email,
        string displayName,
        string? password,
        string status,
        bool markEmailVerified,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var hasEmail = !string.IsNullOrWhiteSpace(email);

        var user = new User
        {
            Id = Guid.CreateVersion7(),
            UserName = userName.Trim(),
            NormalizedUserName = Normalize(userName),
            Email = hasEmail ? email!.Trim() : null,
            NormalizedEmail = hasEmail ? Normalize(email!) : null,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? userName.Trim() : displayName.Trim(),
            Status = status,
            EmailVerifiedAt = markEmailVerified && hasEmail ? now : null,
            ActivatedAt = status == UserStatuses.Active ? now : null,
            CreatedAt = now,
            UpdatedAt = now,
        };

        if (!string.IsNullOrEmpty(password))
        {
            user.Credentials.Add(new Credential
            {
                Id = Guid.CreateVersion7(),
                UserId = user.Id,
                Type = CredentialTypes.Password,
                Secret = hasher.Hash(password),
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);

        return user;
    }

    /// <summary>
    /// 校验密码。参数低于当前策略时会就地重算并回写，返回 SuccessRehashNeeded。
    /// </summary>
    public async Task<PasswordVerificationResult> VerifyPasswordAsync(
        User user,
        string password,
        CancellationToken cancellationToken)
    {
        var credential = await db.Credentials.FirstOrDefaultAsync(
            x => x.UserId == user.Id && x.Type == CredentialTypes.Password,
            cancellationToken);

        if (credential is null)
        {
            return PasswordVerificationResult.Failed;
        }

        var result = hasher.Verify(password, credential.Secret);
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            credential.Secret = hasher.Hash(password);
            credential.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    public async Task RecordLoginAsync(User user, CancellationToken cancellationToken)
    {
        user.LastLoginAt = clock.UtcNow;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<bool> HasPasswordAsync(Guid userId, CancellationToken cancellationToken)
        => db.Credentials.AnyAsync(
            x => x.UserId == userId && x.Type == CredentialTypes.Password,
            cancellationToken);

    public Task<bool> HasTotpAsync(Guid userId, CancellationToken cancellationToken)
        => db.Credentials.AnyAsync(
            x => x.UserId == userId && x.Type == CredentialTypes.Totp,
            cancellationToken);

    public Task<bool> HasPasskeyAsync(Guid userId, CancellationToken cancellationToken)
        => db.Passkeys.AnyAsync(x => x.UserId == userId, cancellationToken);

    /// <summary>只统计可作为 MFA 因子的 Passkey；UV=Preferred 的存量凭据不计入。</summary>
    public Task<bool> HasMfaEligiblePasskeyAsync(Guid userId, CancellationToken cancellationToken)
        => db.Passkeys.AnyAsync(x => x.UserId == userId && x.MfaEligible, cancellationToken);

    public Task<Credential?> FindTotpCredentialAsync(Guid userId, CancellationToken cancellationToken)
        => db.Credentials.FirstOrDefaultAsync(
            x => x.UserId == userId && x.Type == CredentialTypes.Totp,
            cancellationToken);

    /// <summary>
    /// 记录一次密码错误：累加失败次数，达到阈值时写入锁定截止时间。
    /// </summary>
    public async Task<LoginLockoutState> RegisterFailedAttemptAsync(
        User user,
        LockoutSettings settings,
        CancellationToken cancellationToken)
    {
        user.FailedLoginCount += 1;
        user.UpdatedAt = clock.UtcNow;

        if (user.FailedLoginCount >= settings.MaxAttempts)
        {
            user.LockedUntil = clock.UtcNow + settings.Duration;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new LoginLockoutState(user.FailedLoginCount, user.LockedUntil);
    }

    public async Task ResetFailedAttemptsAsync(User user, CancellationToken cancellationToken)
    {
        if (user.FailedLoginCount == 0 && user.LockedUntil is null)
        {
            return;
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed record LoginLockoutState(int FailedCount, DateTimeOffset? LockedUntil);
