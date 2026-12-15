using System.Collections.Concurrent;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

public enum PasskeyCeremonyPurpose
{
    Register,
    Login,
    StepUp,
    MfaVerify,
    MfaEnrollment,
}

public sealed record PasskeyCeremony(
    string Id,
    PasskeyCeremonyPurpose Purpose,
    Guid? UserId,
    string OptionsJson,
    string? SuggestedName,
    DateTimeOffset CreatedAt,
    Guid? ChallengeId = null);

/// <summary>WebAuthn 挑战的中间态，5 分钟有效且通过 TryRemove 原子一次性消费。</summary>
public sealed class PasskeyCeremonyStore(IClock clock)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private const int CleanupThreshold = 1024;

    private readonly ConcurrentDictionary<string, PasskeyCeremony> ceremonies =
        new(StringComparer.Ordinal);

    public string Create(
        PasskeyCeremonyPurpose purpose,
        Guid? userId,
        string optionsJson,
        string? suggestedName,
        Guid? challengeId = null)
    {
        var id = Guid.NewGuid().ToString("N");
        ceremonies[Key(id)] = new PasskeyCeremony(
            id,
            purpose,
            userId,
            optionsJson,
            suggestedName,
            clock.UtcNow,
            challengeId);

        if (ceremonies.Count > CleanupThreshold)
        {
            CleanupExpired();
        }

        return id;
    }

    public PasskeyCeremony? Take(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var key = Key(id);
        if (!ceremonies.TryRemove(key, out var ceremony))
        {
            return null;
        }

        if (clock.UtcNow - ceremony.CreatedAt > Ttl)
        {
            return null;
        }

        return ceremony;
    }

    private void CleanupExpired()
    {
        var cutoff = clock.UtcNow - Ttl;
        foreach (var pair in ceremonies)
        {
            if (pair.Value.CreatedAt < cutoff)
            {
                ceremonies.TryRemove(pair.Key, out _);
            }
        }
    }

    private static string Key(string id) => $"cardo.webauthn:{id}";
}
