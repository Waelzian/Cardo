using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Settings;

/// <summary>
/// IdP 设置存储：只读写 idp.settings。品牌名、SMTP、安全策略与 OIDC 生命周期归 IdP；
/// issuer 来自部署配置，不落库，避免运行时改 origin 破坏 OIDC 回调。
/// </summary>
public sealed class IdpSettingsStore(
    IdpDbContext db,
    IMemoryCache cache,
    IOptions<IdpOptions> options,
    SmtpSecretProtector smtpSecrets,
    IClock clock,
    ILogger<IdpSettingsStore> logger)
{
    private const string CacheKey = "cardo.idp.settings";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);

    public async Task<IdpSettingsSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out IdpSettingsSnapshot? cached) && cached is not null)
        {
            return cached;
        }

        var rows = await db.IdpSettings
            .AsNoTracking()
            .ToDictionaryAsync(x => x.Key, x => x.Value, cancellationToken);

        var snapshot = IdpSettingsBuilder.Build(rows, options.Value.NormalizedIssuer(), stored =>
        {
            var password = smtpSecrets.Unprotect(stored);
            if (password is null)
            {
                logger.LogWarning(
                    "IdP SMTP 口令无法解密（Data Protection 密钥环可能已更换），请重新保存身份邮件设置。");
            }

            return password;
        });

        cache.Set(CacheKey, snapshot, CacheTtl);
        return snapshot;
    }

    public async Task<bool> IsInitializedAsync(CancellationToken cancellationToken)
        => (await GetAsync(cancellationToken)).IsInitialized;

    /// <summary>跨进程变更（CLI 直接改库）后清空进程内安全设置快照。</summary>
    public void Invalidate() => cache.Remove(CacheKey);

    /// <summary>批量写入设置；值为 null 表示删除该键。</summary>
    public async Task SaveAsync(
        IReadOnlyDictionary<string, string?> values,
        Guid? updatedBy,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var existing = await db.IdpSettings.ToListAsync(cancellationToken);

        foreach (var (key, value) in values)
        {
            var row = existing.FirstOrDefault(x => x.Key == key);

            if (value is null)
            {
                if (row is not null)
                {
                    db.IdpSettings.Remove(row);
                }

                continue;
            }

            if (row is null)
            {
                db.IdpSettings.Add(new IdpSetting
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
