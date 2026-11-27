using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Cardo.Platform;

public sealed class PlatformSettingsStore(
    CardoDbContext db,
    IMemoryCache cache,
    IClock clock,
    SmtpSecretProtector smtpSecrets,
    ILogger<PlatformSettingsStore> logger)
{
    private const string CacheKey = "cardo.platform.settings";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);

    public async Task<PlatformSettingsSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out PlatformSettingsSnapshot? cached) && cached is not null)
        {
            return cached;
        }

        var rows = await db.PlatformSettings
            .AsNoTracking()
            .ToDictionaryAsync(x => x.Key, x => x.Value, cancellationToken);

        var snapshot = PlatformSettingsBuilder.Build(rows, stored =>
        {
            var password = smtpSecrets.Unprotect(stored);
            if (password is null)
            {
                logger.LogWarning(
                    "SMTP 口令无法解密（Data Protection 密钥环可能已更换），请重新保存邮件设置。");
            }

            return password;
        });
        cache.Set(CacheKey, snapshot, CacheTtl);
        return snapshot;
    }

    public async Task<bool> IsInitializedAsync(CancellationToken cancellationToken)
        => (await GetAsync(cancellationToken)).IsInitialized;

    /// <summary>
    /// 批量写入设置。值为 null 表示删除该键。
    /// </summary>
    public async Task SaveAsync(
        IReadOnlyDictionary<string, string?> values,
        Guid? updatedBy,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var existing = await db.PlatformSettings.ToListAsync(cancellationToken);

        foreach (var (key, value) in values)
        {
            var row = existing.FirstOrDefault(x => x.Key == key);

            if (value is null)
            {
                if (row is not null)
                {
                    db.PlatformSettings.Remove(row);
                }

                continue;
            }

            if (row is null)
            {
                db.PlatformSettings.Add(new PlatformSetting
                {
                    Key = key,
                    Value = value,
                    UpdatedAt = now,
                    UpdatedBy = updatedBy,
                });

                continue;
            }

            if (row.Value == value)
            {
                continue;
            }

            row.Value = value;
            row.UpdatedAt = now;
            row.UpdatedBy = updatedBy;
        }

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(CacheKey);
    }
}
