using Mc609.Data;
using Mc609.Data.Entities;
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
            ActorName = actorName,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Detail = detail,
            IpAddress = ipAddress,
        });

        await db.SaveChangesAsync(cancellationToken);
    }
}
