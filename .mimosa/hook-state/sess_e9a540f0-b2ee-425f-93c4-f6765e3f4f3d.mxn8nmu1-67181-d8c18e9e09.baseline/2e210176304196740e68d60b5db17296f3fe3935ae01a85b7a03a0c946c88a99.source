using System.Text.Json;
using Cardo.Identity.Settings;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>
/// MFA 变更影响分析。任何可能让生效用户失去全部可用因子且没有绑定路径的
/// 设置/用户/因子变更，在保存前直接拒绝（409 mfa_lockout_risk）。
/// </summary>
public sealed class MfaImpactService(
    IdpDbContext db,
    UserService users,
    IdpAuditEventWriter audit)
{
    public async Task EnsureSafeAsync(
        MfaSettings before,
        MfaSettings after,
        Guid? targetUserId,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var affected = await FindAffectedAsync(before, after, targetUserId, cancellationToken);

        await audit.WriteAsync(
            "security.mfa.impact_checked",
            actorId,
            actorName,
            targetUserId is null ? "platform" : "user",
            targetUserId?.ToString(),
            JsonSerializer.Serialize(new
            {
                before = Describe(before),
                after = Describe(after),
                affected = affected.Count,
                users = affected.Take(20).ToArray(),
            }),
            ip,
            cancellationToken,
            result: affected.Count == 0 ? "success" : "rejected");

        if (affected.Count == 0)
        {
            return;
        }

        throw BusinessErrorException.ConflictWithDetails(
            "mfa_lockout_risk",
            "该变更会让部分用户失去全部可用的多因素认证方式，且没有重新绑定的路径。",
            new Dictionary<string, object?>
            {
                ["affectedCount"] = affected.Count,
                ["affectedUsers"] = affected.Take(20).ToArray(),
            });
    }

    /// <summary>管理员重置 MFA 前：重置后无因子，若仍被要求 MFA 且无绑定路径则拒绝。</summary>
    public async Task EnsureResetSafeAsync(
        User user,
        MfaSettings settings,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var noFactors = new MfaAvailability(false, false, settings.PasskeySatisfiesMfa);
        var willForceRebind = settings.Policy != MfaPolicies.Disabled;
        var required = willForceRebind || MfaPolicy.EffectiveRequired(user, settings, noFactors);
        var canEnroll = MfaPolicy.CanSatisfyByEnrollment(settings);

        if (required && !canEnroll)
        {
            await audit.WriteAsync(
                "security.mfa.impact_checked",
                actorId,
                actorName,
                "user",
                user.Id.ToString(),
                """{"operation":"reset","affected":1}""",
                ip,
                cancellationToken,
                result: "rejected");

            throw BusinessErrorException.ConflictWithDetails(
                "mfa_lockout_risk",
                "重置后该用户仍被要求多因素认证，但平台没有可用的绑定方式。",
                new Dictionary<string, object?>
                {
                    ["affectedCount"] = 1,
                    ["affectedUsers"] = new[] { user.UserName },
                });
        }
    }

    /// <summary>返回在变更后仍被要求 MFA、但既无可用因子也无绑定路径的用户。</summary>
    public async Task<List<string>> FindAffectedAsync(
        MfaSettings before,
        MfaSettings after,
        Guid? targetUserId,
        CancellationToken cancellationToken)
    {
        var query = db.Users
            .AsNoTracking()
            .Where(x => x.Status == UserStatuses.Active);

        if (targetUserId is { } id)
        {
            query = query.Where(x => x.Id == id);
        }

        var candidates = await query.ToListAsync(cancellationToken);
        var canEnrollAfter = MfaPolicy.CanSatisfyByEnrollment(after);
        var affected = new List<string>();

        foreach (var user in candidates)
        {
            var hasTotp = await users.HasTotpAsync(user.Id, cancellationToken);
            var hasPasskey = await users.HasMfaEligiblePasskeyAsync(user.Id, cancellationToken);

            var availabilityBefore = MfaPolicy.CheckAvailability(hasTotp, hasPasskey, before);
            var availabilityAfter = MfaPolicy.CheckAvailability(hasTotp, hasPasskey, after);

            var requiredBefore = MfaPolicy.EffectiveRequired(user, before, availabilityBefore);
            var requiredAfter = MfaPolicy.EffectiveRequired(user, after, availabilityAfter);

            if ((requiredBefore || requiredAfter)
                && !MfaPolicy.Satisfies(availabilityAfter)
                && !canEnrollAfter)
            {
                affected.Add(user.UserName);
            }
        }

        return affected;
    }

    private static object Describe(MfaSettings settings) => new
    {
        policy = settings.Policy,
        totpEnabled = settings.TotpEnabled,
        passkeyEnabled = settings.PasskeyEnabled,
        passkeySatisfiesMfa = settings.PasskeySatisfiesMfa,
    };
}
