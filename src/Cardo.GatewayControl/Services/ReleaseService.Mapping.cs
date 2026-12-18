using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReleaseService
{
    private static ReleaseSummary ToSummary(GatewayRelease release)
        => new(
            release.Id,
            release.DeploymentId,
            release.SnapshotId,
            release.Version,
            release.Status,
            release.Source,
            release.Scope,
            release.ScopeEnvironmentId,
            release.TargetReleaseId,
            release.PreviousReleaseId,
            release.ChangeCount,
            release.Note,
            release.FailureSummary,
            release.ExecutorId,
            release.CreatedAt,
            release.CreatedBy,
            release.CreatedByName,
            release.StartedAt,
            release.CompletedAt,
            release.CancelRequestedAt,
            release.RetryOf);

    private static ReleaseStepResponse ToStep(ReleaseStep step)
        => new(
            step.Id,
            step.Sequence,
            step.Phase,
            step.Action,
            step.Kind,
            step.ResourceId,
            step.Before,
            step.After,
            step.HttpStatus,
            step.Error,
            step.CompensationStatus,
            step.StartedAt,
            step.CompletedAt);

    private static JsonObject ParseObject(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
