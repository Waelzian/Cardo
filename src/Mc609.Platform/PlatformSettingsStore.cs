using System.Globalization;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Mc609.Platform;

public sealed class PlatformSettingsStore(Mc609DbContext db, IMemoryCache cache, IClock clock)
{
    private const string CacheKey = "mc609.platform.settings";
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

        var snapshot = Build(rows);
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

    private static PlatformSettingsSnapshot Build(IReadOnlyDictionary<string, string> rows)
    {
        string? Get(string key)
            => rows.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

        var initializedAtRaw = Get(PlatformSettingKeys.InitializedAt);
        DateTimeOffset? initializedAt = DateTimeOffset.TryParse(
            initializedAtRaw,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed
            : null;

        return new PlatformSettingsSnapshot
        {
            PlatformName = Get(PlatformSettingKeys.PlatformName) ?? "MC609",
            PublicBaseUrl = Get(PlatformSettingKeys.PublicBaseUrl),
            IsInitialized = initializedAt is not null,
            InitializedAt = initializedAt,
            Smtp = new SmtpSettings
            {
                Enabled = bool.TryParse(Get(PlatformSettingKeys.SmtpEnabled), out var enabled) && enabled,
                Host = Get(PlatformSettingKeys.SmtpHost),
                Port = int.TryParse(Get(PlatformSettingKeys.SmtpPort), out var port) ? port : 587,
                User = Get(PlatformSettingKeys.SmtpUser),
                Password = Get(PlatformSettingKeys.SmtpPassword),
                From = Get(PlatformSettingKeys.SmtpFrom),
                UseStartTls = !bool.TryParse(Get(PlatformSettingKeys.SmtpUseStartTls), out var tls) || tls,
            },
        };
    }
}
