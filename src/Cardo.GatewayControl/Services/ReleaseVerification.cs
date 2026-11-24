using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>读回验证：每个期望资源 GET，脱敏后与期望字段子集一致才通过。</summary>
public sealed class ReleaseVerification(
    CardoDbContext db,
    ApisixAdminClient apisix,
    IClock clock)
{
    public async Task<VerifyOutcome> VerifyAsync(
        GatewayRelease release,
        IReadOnlyList<DesiredResource> desired,
        ApisixConnection connection,
        PluginSchemaSet pluginSchemas,
        int sequenceStart,
        CancellationToken cancellationToken)
    {
        var sequence = sequenceStart;
        var liveBodies = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        string? error = null;

        foreach (var resource in desired
                     .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                     .ThenBy(x => x.ResourceId, StringComparer.Ordinal))
        {
            sequence++;
            var step = new ReleaseStep
            {
                Id = Guid.CreateVersion7(),
                ReleaseId = release.Id,
                Sequence = sequence,
                Phase = ReleaseStepPhases.Verify,
                Action = ReleaseStepActions.Verify,
                Kind = resource.Kind,
                ResourceId = resource.ResourceId,
                AfterHash = resource.Hash,
                StartedAt = clock.UtcNow,
            };

            db.ReleaseSteps.Add(step);

            try
            {
                var read = await apisix.GetResourceAsync(
                    connection,
                    ReleaseCompensation.ApiKind(resource.Kind),
                    resource.ResourceId,
                    cancellationToken);

                step.HttpStatus = read.StatusCode;

                if (!read.Ok || read.Value is null)
                {
                    step.Error = "读回失败。";
                    error ??= $"{resource.Kind} {resource.ResourceId} 读回失败。";
                }
                else
                {
                    var live = ObservedSanitizer.Sanitize(
                        resource.Kind,
                        read.Value,
                        pluginSchemas.Select(resource.Kind == SnapshotResourceKinds.StreamRoute));

                    if (!ApisixVerification.MatchesManaged(resource.Body, live))
                    {
                        step.Error = "读回字段与期望不一致。";
                        error ??= $"{resource.Kind} {resource.ResourceId} 读回不一致。";
                    }
                    else
                    {
                        liveBodies[ApisixObservedReader.Key(resource.Kind, resource.ResourceId)] = live;
                    }
                }
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                step.Error = ex.Message.Length <= 1000 ? ex.Message : ex.Message[..1000];
                error ??= $"{resource.Kind} {resource.ResourceId} 读回异常。";
            }

            step.CompletedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return new VerifyOutcome(error is null, liveBodies, error);
    }
}
