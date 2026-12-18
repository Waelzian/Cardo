using Cardo.Data;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerCommandDispatcher
{
    private const int MaxTaskDispatchBatch = 1000;

    private async Task DispatchTaskQueuedCoreAsync(
        CardoDbContext db,
        ServerAgentSessionHub hub,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        var attempted = new HashSet<Guid>();

        while (true)
        {
            var commands = await db.ServerCommands
                .Where(x => x.TaskId == taskId
                            && x.Status == ServerCommandStatuses.Queued
                            && db.Servers.Any(s => s.Id == x.ServerId
                                                   && s.DeletedAt == null
                                                   && s.Status == ServerStatuses.Active))
                .OrderBy(x => x.RequestedAt)
                .ThenBy(x => x.Id)
                .Take(MaxTaskDispatchBatch)
                .ToListAsync(cancellationToken);

            if (commands.Count == 0)
            {
                return;
            }

            var progressed = false;
            var gateFull = false;

            foreach (var command in commands)
            {
                if (!attempted.Add(command.Id) || !hub.IsOnline(command.ServerId))
                {
                    continue;
                }

                var server = await db.Servers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == command.ServerId && x.DeletedAt == null,
                        cancellationToken);

                var outcome = await DispatchAsync(command, server, cancellationToken);
                if (outcome is DispatchOutcome.Dispatched or DispatchOutcome.Failed)
                {
                    progressed = true;
                }
                else if (outcome == DispatchOutcome.Limited)
                {
                    gateFull = true;
                    break;
                }
            }

            if (!progressed || gateFull || commands.Count < MaxTaskDispatchBatch)
            {
                return;
            }
        }
    }
}
