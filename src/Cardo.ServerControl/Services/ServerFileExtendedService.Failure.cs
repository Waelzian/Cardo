using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerFileExtendedService
{
    private async Task FailRequestAsync(
        ServerFileTransfer entity,
        Guid serverId,
        string auditAction,
        Actor actor,
        IReadOnlyList<string> paths,
        string? destination,
        int? mode,
        string? format,
        string error,
        CancellationToken cancellationToken)
    {
        entity.Status = ServerFileTransferStatuses.Failed;
        entity.CompletedAt = clock.UtcNow;
        entity.Error = error;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            auditAction,
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new
            {
                paths,
                destination,
                mode,
                format,
                success = false,
                error,
            }),
            actor.IpAddress,
            cancellationToken,
            result: "failure");
    }
}
