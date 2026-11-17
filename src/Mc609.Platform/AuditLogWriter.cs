using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Platform;

public sealed class AuditLogWriter(Mc609DbContext db, IClock clock)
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
        db.AuditLogs.Add(new AuditLog
        {
            OccurredAt = clock.UtcNow,
            ActorId = actorId,
            ActorName = Truncate(actorName, Mc609Limits.AuditActorNameMaxLength),
            Action = TruncateRequired(action, Mc609Limits.AuditActionMaxLength),
            TargetType = Truncate(targetType, Mc609Limits.AuditTargetTypeMaxLength),
            TargetId = Truncate(targetId, Mc609Limits.AuditTargetIdMaxLength),
            Detail = detail,
            IpAddress = Truncate(ipAddress, Mc609Limits.AuditIpMaxLength),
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
