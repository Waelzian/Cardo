using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Platform;

public sealed class AuditEventWriter(CardoDbContext db, IClock clock)
{
    public async Task WriteAsync(
        string action,
        Guid? actorId,
        string? actorName,
        string? targetType,
        string? targetId,
        string? detail,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredAt = clock.UtcNow,
            ActorId = actorId,
            ActorName = Truncate(actorName, CardoLimits.AuditActorNameMaxLength),
            Action = TruncateRequired(action, CardoLimits.AuditActionMaxLength),
            TargetType = Truncate(targetType, CardoLimits.AuditTargetTypeMaxLength),
            TargetId = Truncate(targetId, CardoLimits.AuditTargetIdMaxLength),
            Detail = detail,
            IpAddress = Truncate(ipAddress, CardoLimits.AuditIpMaxLength),
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? Truncate(string? value, int maxLength)
        => value is null || value.Length <= maxLength
            ? value
            : value[..SafeLength(value, maxLength)];

    private static string TruncateRequired(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..SafeLength(value, maxLength)];

    /// <summary>避免在 UTF-16 代理对中间截断，否则写库时会变成非法字符串。</summary>
    private static int SafeLength(string value, int maxLength)
        => char.IsHighSurrogate(value[maxLength - 1]) ? maxLength - 1 : maxLength;
}
