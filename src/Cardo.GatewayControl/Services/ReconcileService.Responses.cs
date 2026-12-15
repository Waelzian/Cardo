using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReconcileService
{
    private async Task<ReconcileRunResponse> FinishAsync(
        ReconcileRun run,
        string status,
        string? error,
        List<JsonObject> steps,
        Actor actor,
        CancellationToken cancellationToken)
    {
        run.Status = status;
        run.ErrorSummary = error is null || error.Length <= 1000 ? error : error[..1000];
        run.Steps = new JsonArray(steps.Select(x => (JsonNode)x.DeepClone()).ToArray()).ToJsonString();
        run.CompletedAt = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            status == ReconcileRunStatuses.Converged ? "gateway.reconcile.succeeded" : "gateway.reconcile.failed",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            run.DeploymentId.ToString(),
            JsonSerializer.Serialize(new { run_id = run.Id, status, error }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(run);
    }

    private static ReconcileRunResponse ToResponse(ReconcileRun run)
    {
        JsonArray steps;

        try
        {
            steps = JsonNode.Parse(run.Steps) as JsonArray ?? [];
        }
        catch (JsonException)
        {
            steps = [];
        }

        return new ReconcileRunResponse(
            run.Id,
            run.DeploymentId,
            run.ReleaseId,
            run.Status,
            run.StartedAt,
            run.CompletedAt,
            run.ErrorSummary,
            steps);
    }
}
