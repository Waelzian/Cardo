using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Security;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Services;

public sealed class UserService(Mc609DbContext db, Argon2PasswordHasher hasher, IClock clock)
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
        return db.Users
            .Include(x => x.PasswordCredential)
            .FirstOrDefaultAsync(x => x.NormalizedUserName == normalized, cancellationToken);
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

    public async Task<User> CreateAsync(
        string userName,
        string? email,
        string displayName,
        string password,
        bool isPlatformAdmin,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            UserName = userName.Trim(),
            NormalizedUserName = Normalize(userName),
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            NormalizedEmail = string.IsNullOrWhiteSpace(email) ? null : Normalize(email),
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? userName.Trim() : displayName.Trim(),
            IsEnabled = true,
            IsPlatformAdmin = isPlatformAdmin,
            CreatedAt = now,
            UpdatedAt = now,
        };

        user.PasswordCredential = new Credential
        {
            Id = Guid.CreateVersion7(),
            UserId = user.Id,
            Type = CredentialTypes.Password,
            Secret = hasher.Hash(password),
            CreatedAt = now,
            UpdatedAt = now,
        };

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
        var credential = user.PasswordCredential;
        if (credential is null || credential.Type != CredentialTypes.Password)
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
}
