using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl.Grpc;

public sealed partial class GatewayAgentGrpcEndpoint
{
    private async Task HandleMessageAsync(
        Guid agentId,
        GatewaySessionConnection connection,
        AgentMessage message,
        CancellationToken cancellationToken)
    {
        switch (message.PayloadCase)
        {
            case AgentMessage.PayloadOneofCase.GatewayCommandAccepted:
                await HandleAcceptedAsync(agentId, message.GatewayCommandAccepted, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.GatewayCommandProgress:
                await HandleProgressAsync(agentId, message.GatewayCommandProgress, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.GatewayCommandResult:
                if (connection.TryCompleteEphemeral(message.GatewayCommandResult))
                {
                    break;
                }

                try
                {
                    await HandleResultAsync(agentId, message.GatewayCommandResult, cancellationToken);
                }
                finally
                {
                    connection.RemoveInFlight(ParseGuid(message.GatewayCommandResult.CommandId));
                }

                break;

            case AgentMessage.PayloadOneofCase.GatewayHeartbeat:
                await HandleHeartbeatAsync(agentId, connection, message.GatewayHeartbeat, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.GatewayEvents:
                await HandleEventsAsync(agentId, message.GatewayEvents, cancellationToken);
                break;
        }
    }

    private async Task HandleAcceptedAsync(
        Guid agentId,
        GatewayCommandAccepted accepted,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(accepted.CommandId, out var commandId))
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
        await service.AcceptCommandAsync(agentId, commandId, cancellationToken);
    }

    private async Task HandleProgressAsync(
        Guid agentId,
        GatewayCommandProgress progress,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(progress.CommandId, out var commandId))
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
        await service.TouchCommandLeaseAsync(agentId, commandId, cancellationToken);
    }

    private async Task HandleResultAsync(
        Guid agentId,
        GatewayCommandResult result,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(result.CommandId, out var commandId))
        {
            return;
        }

        JsonElement? payload = null;
        if (!string.IsNullOrWhiteSpace(result.ResultJson))
        {
            try
            {
                using var document = JsonDocument.Parse(result.ResultJson);
                payload = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                payload = JsonSerializer.SerializeToElement(new { raw = result.ResultJson });
            }
        }

        using var scope = scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
        var installations = scope.ServiceProvider.GetRequiredService<PluginInstallationService>();
        var agent = await service.GetEntityAsync(agentId, cancellationToken);
        var command = await service.ReportResultAsync(
            agent,
            commandId,
            new AgentCommandResultRequest(
                result.Status,
                payload,
                string.IsNullOrWhiteSpace(result.Error) ? null : result.Error,
                string.IsNullOrWhiteSpace(result.ErrorCode) ? null : result.ErrorCode),
            cancellationToken);

        if (command.InstallationId is not null)
        {
            await installations.HandleCommandResultAsync(command, cancellationToken);
        }
    }

    private async Task HandleHeartbeatAsync(
        Guid agentId,
        GatewaySessionConnection connection,
        GatewayHeartbeat heartbeat,
        CancellationToken cancellationToken)
    {
        var update = new GatewayHeartbeatUpdate(
            heartbeat.RuntimeManifest,
            heartbeat.ConfigHash,
            heartbeat.LastErrorCode,
            heartbeat.LastErrorMessage,
            heartbeat.LastErrorAtUnix == 0
                ? null
                : DateTimeOffset.FromUnixTimeSeconds(heartbeat.LastErrorAtUnix),
            heartbeat.ConfigRevision);

        using var scope = scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
        var result = await service.HeartbeatFromProtocolAsync(agentId, update, cancellationToken);
        connection.TryEnqueue(new ServerMessage
        {
            GatewayHeartbeatAck = new GatewayHeartbeatAck
            {
                ServerTimeUnix = result.ServerTime.ToUnixTimeSeconds(),
                PendingCommands = result.PendingCommands,
                DesiredConfigRevision = result.DesiredConfigRevision,
                Draining = result.Draining,
            },
        });
    }

    private async Task HandleEventsAsync(
        Guid agentId,
        GatewayEventBatch batch,
        CancellationToken cancellationToken)
    {
        var events = batch.Events
            .Select(x => new GatewayAgentEventInput(
                x.EventId,
                x.Code,
                x.Message,
                x.AtUnix == 0 ? DateTimeOffset.MinValue : DateTimeOffset.FromUnixTimeSeconds(x.AtUnix)))
            .ToList();

        using var scope = scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<GatewayAgentService>();
        await service.ApplyEventsAsync(agentId, events, batch.Replay, cancellationToken);
    }

    private static Guid ParseGuid(string value)
        => Guid.TryParse(value, out var id) ? id : Guid.Empty;
}
