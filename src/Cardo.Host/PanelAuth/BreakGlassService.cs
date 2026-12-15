using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 本地 break-glass 管理员：绕过 IdP 直接进入控制面。口令只存 Argon2id 哈希；
/// 默认禁用，由安装/开发脚本注入初始口令或 CLI 轮换后启用。
/// </summary>
public sealed class BreakGlassService(
    CardoDbContext db,
    Argon2PasswordHasher hasher,
    IClock clock,
    IOptions<PanelOptions> options)
{
    public async Task<bool> IsEnabledAsync(CancellationToken cancellationToken)
        => await db.BreakGlassCredentials
            .AsNoTracking()
            .AnyAsync(x => x.Id == 1 && x.Enabled, cancellationToken);

    public async Task<BreakGlassStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken)
    {
        var row = await db.BreakGlassCredentials
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);

        return new BreakGlassStatusSnapshot(row is not null, row?.Enabled == true, row?.UpdatedAt);
    }

    public async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (await db.BreakGlassCredentials.AnyAsync(cancellationToken))
        {
            return;
        }

        var initial = options.Value.BreakGlassInitialPassword;
        if (string.IsNullOrWhiteSpace(initial))
        {
            return;
        }

        db.BreakGlassCredentials.Add(new BreakGlassCredential
        {
            Id = 1,
            PasswordHash = hasher.Hash(initial),
            Enabled = true,
            UpdatedAt = clock.UtcNow,
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> VerifyAsync(string password, CancellationToken cancellationToken)
    {
        var row = await db.BreakGlassCredentials
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);

        return row is { Enabled: true }
               && hasher.Verify(password, row.PasswordHash) != PasswordVerificationResult.Failed;
    }

    public async Task RotateAsync(string password, Guid? actorId, CancellationToken cancellationToken)
    {
        var row = await db.BreakGlassCredentials.FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);

        if (row is null)
        {
            row = new BreakGlassCredential { Id = 1 };
            db.BreakGlassCredentials.Add(row);
        }

        row.PasswordHash = hasher.Hash(password);
        row.Enabled = true;
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedBy = actorId;

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SetEnabledAsync(bool enabled, Guid? actorId, CancellationToken cancellationToken)
    {
        var row = await db.BreakGlassCredentials.FirstOrDefaultAsync(x => x.Id == 1, cancellationToken)
                  ?? throw new InvalidOperationException("break-glass 口令尚未初始化。");

        row.Enabled = enabled;
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedBy = actorId;

        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed record BreakGlassStatusSnapshot(
    bool Initialized,
    bool Enabled,
    DateTimeOffset? UpdatedAt);
