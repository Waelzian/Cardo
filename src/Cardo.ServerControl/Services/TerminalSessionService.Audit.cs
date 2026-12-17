using System.Text.Json;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;

namespace Cardo.ServerControl.Services;

public sealed partial class TerminalSessionService
{
    private async Task WriteOpenDeniedAsync(
        Guid serverId,
        Actor actor,
        string code,
        string message,
        CancellationToken cancellationToken)
        => await audit.WriteAsync(
            "server.terminal.open",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { success = false, reason = code, message }),
            actor.IpAddress,
            cancellationToken,
            result: "failure");
}
