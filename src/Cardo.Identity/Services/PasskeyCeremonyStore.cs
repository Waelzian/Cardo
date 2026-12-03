using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Caching.Memory;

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

/// <summary>WebAuthn 挑战的中间态，5 分钟有效且一次性使用。</summary>
public sealed class PasskeyCeremonyStore(IMemoryCache cache, IClock clock)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    public string Create(
        PasskeyCeremonyPurpose purpose,
        Guid? userId,
        string optionsJson,
        string? suggestedName,
        Guid? challengeId = null)
    {
        var id = Guid.NewGuid().ToString("N");
        cache.Set(
            Key(id),
            new PasskeyCeremony(id, purpose, userId, optionsJson, suggestedName, clock.UtcNow, challengeId),
            Ttl);

        return id;
    }

    public PasskeyCeremony? Take(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || !cache.TryGetValue(Key(id), out PasskeyCeremony? ceremony) || ceremony is null)
        {
            return null;
        }

        cache.Remove(Key(id));
        return ceremony;
    }

    private static string Key(string id) => $"cardo.webauthn:{id}";
}
