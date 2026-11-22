using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 按已执行步骤的逆序补偿：before 为空则删除，before 非空则写回旧体。
/// 补偿后逐项读回确认；任一失败即 inconsistent。
/// </summary>
public sealed class ReleaseCompensation(
    CardoDbContext db,
    ApisixAdminClient apisix,
    IClock clock)
{
    public async Task<bool> CompensateAsync(
        GatewayRelease release,
        IReadOnlyList<ReleaseStep> executed,
        ApisixConnection connection,
        int sequenceStart,
        CancellationToken cancellationToken)
    {
        var sequence = sequenceStart;
        var allSucceeded = true;

        foreach (var step in executed.AsEnumerable().Reverse())
        {
            sequence++;
            var before = Parse(step.Before);
            var action = before is null ? ReleaseStepActions.Delete : ReleaseStepActions.Update;

            var compensation = new ReleaseStep
            {
                Id = Guid.CreateVersion7(),
                ReleaseId = release.Id,
                Sequence = sequence,
                Phase = ReleaseStepPhases.Compensate,
                Action = action,
                Kind = step.Kind,
                ResourceId = step.ResourceId,
                Before = step.After,
                After = step.Before,
                BeforeHash = step.AfterHash,
                AfterHash = step.BeforeHash,
                StartedAt = clock.UtcNow,
            };

            db.ReleaseSteps.Add(compensation);

            try
            {
                var result = before is null
                    ? await apisix.DeleteResourceAsync(
                        connection,
                        ApiKind(step.Kind),
                        step.ResourceId!,
                        cancellationToken)
                    : await apisix.PutResourceAsync(
                        connection,
                        ApiKind(step.Kind),
                        step.ResourceId!,
                        before,
                        cancellationToken);

                compensation.HttpStatus = result.StatusCode;
                compensation.Error = result.Ok ? null : Truncate(result.Error);

                if (!result.Ok)
                {
                    compensation.CompensationStatus = CompensationStatuses.Failed;
                    allSucceeded = false;
                }
                else
                {
                    var readBack = await apisix.GetResourceAsync(
                        connection,
                        ApiKind(step.Kind),
                        step.ResourceId!,
                        cancellationToken);

                    var confirmed = before is null
                        ? !readBack.Ok && readBack.StatusCode == 404
                        : readBack.Ok
                          && readBack.Value is not null
                          && ApisixVerification.Matches(before, readBack.Value);

                    compensation.CompensationStatus = confirmed
                        ? CompensationStatuses.Succeeded
                        : CompensationStatuses.Failed;

                    if (!confirmed)
                    {
                        compensation.Error = "补偿后读回不一致。";
                        allSucceeded = false;
                    }
                }
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                compensation.CompensationStatus = CompensationStatuses.Failed;
                compensation.Error = Truncate(ex.Message);
                allSucceeded = false;
            }

            compensation.CompletedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return allSucceeded;
    }

    private static JsonNode? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    internal static string ApiKind(string? kind)
        => kind == "route" ? ApisixResourceKinds.Route : ApisixResourceKinds.Upstream;

    private static string? Truncate(string? value)
        => value is null || value.Length <= 1000 ? value : value[..1000];
}
