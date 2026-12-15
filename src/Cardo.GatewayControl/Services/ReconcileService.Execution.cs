using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReconcileService
{
    private async Task<(bool Ok, string? Error)> ExecuteAsync(
        ApisixConnection connection,
        GatewayRelease release,
        Operation operation,
        int sequence,
        List<JsonObject> steps,
        CancellationToken cancellationToken)
    {
        try
        {
            if (operation.Action == ReleaseStepActions.Update)
            {
                var guard = await ResourceWriteGuard.CheckAsync(
                    apisix,
                    connection,
                    ReleaseCompensation.ApiKind(operation.Kind),
                    operation.ResourceId,
                    operation.ExpectedModifiedIndex,
                    cancellationToken);

                if (guard is not null)
                {
                    steps.Add(StepJson(
                        sequence,
                        ReleaseStepPhases.Apply,
                        operation.Action,
                        operation.Kind,
                        operation.ResourceId,
                        null,
                        guard,
                        null));
                    return (false, guard);
                }
            }

            var result = operation.Action == ReleaseStepActions.Delete
                ? await apisix.DeleteResourceAsync(
                    connection,
                    ReleaseCompensation.ApiKind(operation.Kind),
                    operation.ResourceId,
                    cancellationToken)
                : await apisix.PutResourceAsync(
                    connection,
                    ReleaseCompensation.ApiKind(operation.Kind),
                    operation.ResourceId,
                    WithSecrets(operation.After!, operation.Secrets),
                    cancellationToken);

            steps.Add(StepJson(
                sequence,
                ReleaseStepPhases.Apply,
                operation.Action,
                operation.Kind,
                operation.ResourceId,
                result.StatusCode,
                scrubber.ScrubAndTruncate(result.Error, operation.Secrets),
                null));

            return (result.Ok, result.Error);
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            steps.Add(StepJson(
                sequence,
                ReleaseStepPhases.Apply,
                operation.Action,
                operation.Kind,
                operation.ResourceId,
                null,
                scrubber.ScrubAndTruncate(ex.Message),
                null));

            return (false, scrubber.ScrubAndTruncate(ex.Message));
        }
    }

    private async Task<bool> CompensateAsync(
        ApisixConnection connection,
        GatewayRelease release,
        IReadOnlyList<AppliedStep> applied,
        int sequence,
        List<JsonObject> steps,
        CancellationToken cancellationToken)
    {
        var allSucceeded = true;

        foreach (var step in applied.Reverse())
        {
            sequence++;

            try
            {
                if (step.Before is not null && ContainsMarker(WithSecrets(step.Before, step.BeforeSecrets)))
                {
                    allSucceeded = false;
                    steps.Add(StepJson(
                        sequence,
                        ReleaseStepPhases.Compensate,
                        ReleaseStepActions.Update,
                        step.Kind,
                        step.ResourceId,
                        null,
                        "密钥占位符无法还原，已跳过补偿。",
                        CompensationStatuses.Failed));
                    continue;
                }

                var result = step.Before is null
                    ? await apisix.DeleteResourceAsync(
                        connection,
                        ReleaseCompensation.ApiKind(step.Kind),
                        step.ResourceId,
                        cancellationToken)
                    : await apisix.PutResourceAsync(
                        connection,
                        ReleaseCompensation.ApiKind(step.Kind),
                        step.ResourceId,
                        WithSecrets(step.Before, step.BeforeSecrets),
                        cancellationToken);

                if (!result.Ok)
                {
                    allSucceeded = false;
                }

                steps.Add(StepJson(
                    sequence,
                    ReleaseStepPhases.Compensate,
                    step.Before is null ? ReleaseStepActions.Delete : ReleaseStepActions.Update,
                    step.Kind,
                    step.ResourceId,
                    result.StatusCode,
                    result.Error,
                    result.Ok ? CompensationStatuses.Succeeded : CompensationStatuses.Failed));
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                allSucceeded = false;
                steps.Add(StepJson(
                    sequence,
                    ReleaseStepPhases.Compensate,
                    step.Before is null ? ReleaseStepActions.Delete : ReleaseStepActions.Update,
                    step.Kind,
                    step.ResourceId,
                    null,
                    ex.Message,
                    CompensationStatuses.Failed));
            }
        }

        return allSucceeded;
    }

    private async Task HeartbeatAsync(
        Guid deploymentId,
        string owner,
        ReleaseControl control,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using var scope = scopeFactory.CreateScope();
                var heartbeatLeases = scope.ServiceProvider.GetRequiredService<ClusterLeaseStore>();

                if (!await heartbeatLeases.RenewAsync(deploymentId, owner, cancellationToken))
                {
                    control.MarkLeaseLost();
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // 正常结束。
        }
    }

    private static JsonObject StepJson(
        int sequence,
        string phase,
        string action,
        string kind,
        string resourceId,
        int? httpStatus,
        string? error,
        string? compensationStatus)
        => new()
        {
            ["sequence"] = sequence,
            ["phase"] = phase,
            ["action"] = action,
            ["kind"] = kind,
            ["resourceId"] = resourceId,
            ["httpStatus"] = httpStatus,
            ["error"] = error,
            ["compensationStatus"] = compensationStatus,
        };

    private sealed record Operation(
        string Action,
        string Kind,
        string ResourceId,
        JsonNode? Before,
        JsonNode? After,
        string? Error,
        IReadOnlyList<CompiledSecret> Secrets,
        IReadOnlyList<CompiledSecret> BeforeSecrets,
        long? ExpectedModifiedIndex);

    private sealed record AppliedStep(
        string Kind,
        string ResourceId,
        JsonNode? Before,
        IReadOnlyList<CompiledSecret> BeforeSecrets);
}
