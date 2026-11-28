using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 按已执行步骤的逆序补偿：before 为空则删除，before 非空则写回旧体。
/// 密钥从步骤密文恢复；补偿后逐项读回确认，任一失败即 inconsistent。
/// </summary>
public sealed class ReleaseCompensation(
    CardoDbContext db,
    ApisixAdminClient apisix,
    GatewaySecretProtector protector,
    SecretScrubber scrubber,
    IClock clock)
{
    public async Task<bool> CompensateAsync(
        GatewayRelease release,
        IReadOnlyList<ReleaseStep> executed,
        ApisixConnection connection,
        PluginSchemaSet pluginSchemas,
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
                BeforeSecrets = step.AfterSecrets,
                AfterSecrets = step.BeforeSecrets,
                StartedAt = clock.UtcNow,
            };

            db.ReleaseSteps.Add(compensation);

            try
            {
                JsonNode? restoreBody = before;

                if (before is not null)
                {
                    var restored = WithSecrets(before, step.BeforeSecrets);

                    // 外部写入的密钥不在历史快照时 before 只剩占位符；此时写回等于把 marker 发给 APISIX。
                    if (ContainsMarker(restored))
                    {
                        compensation.CompensationStatus = CompensationStatuses.Failed;
                        compensation.Error = "密钥占位符无法还原，已跳过补偿。";
                        compensation.CompletedAt = clock.UtcNow;
                        allSucceeded = false;
                        await db.SaveChangesAsync(cancellationToken);
                        continue;
                    }

                    restoreBody = restored;
                }

                var result = restoreBody is null
                    ? await apisix.DeleteResourceAsync(
                        connection,
                        ApiKind(step.Kind),
                        step.ResourceId!,
                        cancellationToken)
                    : await apisix.PutResourceAsync(
                        connection,
                        ApiKind(step.Kind),
                        step.ResourceId!,
                        restoreBody,
                        cancellationToken);

                compensation.HttpStatus = result.StatusCode;
                compensation.Error = result.Ok
                    ? null
                    : scrubber.ScrubValuesAndTruncate(result.Error, SecretValues(step.BeforeSecrets));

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
                          && ApisixVerification.Matches(
                              before,
                              ObservedSanitizer.Sanitize(
                                  step.Kind!,
                                  readBack.Value,
                                  pluginSchemas.Select(
                                      step.Kind == SnapshotResourceKinds.StreamRoute),
                                  SecretPathsOf(step.BeforeSecrets)));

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
            catch (Exception ex) when (ex is ApisixException or HttpRequestException or InvalidOperationException)
            {
                compensation.CompensationStatus = CompensationStatuses.Failed;
                compensation.Error = scrubber.ScrubValuesAndTruncate(ex.Message, SecretValues(step.BeforeSecrets));
                allSucceeded = false;
            }

            compensation.CompletedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return allSucceeded;
    }

    private JsonObject WithSecrets(JsonNode body, string? sealedSecrets)
    {
        var result = (JsonObject)body.DeepClone();

        foreach (var pair in OpenSecrets(sealedSecrets))
        {
            SecretPaths.Set(result, pair.Key, pair.Value);
        }

        return result;
    }

    private IReadOnlyDictionary<string, string> OpenSecrets(string? sealedSecrets)
    {
        if (string.IsNullOrEmpty(sealedSecrets))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(
                       protector.UnprotectPluginSecret(sealedSecrets))
                   ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            throw new InvalidOperationException("步骤密钥无法解密，补偿中止。");
        }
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
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string ApiKind(string? kind) => kind switch
    {
        SnapshotResourceKinds.Route => ApisixResourceKinds.Route,
        SnapshotResourceKinds.StreamRoute => ApisixResourceKinds.StreamRoute,
        SnapshotResourceKinds.Upstream => ApisixResourceKinds.Upstream,
        SnapshotResourceKinds.Ssl => ApisixResourceKinds.Ssl,
        SnapshotResourceKinds.Consumer => ApisixResourceKinds.Consumer,
        SnapshotResourceKinds.Credential => ApisixResourceKinds.Credential,
        SnapshotResourceKinds.ConsumerGroup => ApisixResourceKinds.ConsumerGroup,
        SnapshotResourceKinds.GlobalRule => ApisixResourceKinds.GlobalRule,
        SnapshotResourceKinds.PluginMetadata => ApisixResourceKinds.PluginMetadata,
        SnapshotResourceKinds.Service => ApisixResourceKinds.Service,
        SnapshotResourceKinds.PluginConfig => ApisixResourceKinds.PluginConfig,
        SnapshotResourceKinds.Proto => ApisixResourceKinds.Proto,
        _ => ApisixResourceKinds.Upstream,
    };

    private IReadOnlyList<string> SecretPathsOf(string? sealedSecrets)
    {
        try
        {
            return OpenSecrets(sealedSecrets).Keys.ToList();
        }
        catch (InvalidOperationException)
        {
            return [];
        }
    }

    private IReadOnlyList<string> SecretValues(string? sealedSecrets)
    {
        try
        {
            return OpenSecrets(sealedSecrets).Values.ToList();
        }
        catch (InvalidOperationException)
        {
            return [];
        }
    }

    private static bool ContainsMarker(JsonNode node)
        => node switch
        {
            JsonObject obj => obj.Any(x => ContainsMarker(x.Value!)),
            JsonArray array => array.Any(x => x is not null && ContainsMarker(x)),
            JsonValue value => value.TryGetValue<string>(out var text) && SecretMarker.IsAnyMarker(text),
            _ => false,
        };

    private static string? Truncate(string? value)
        => value is null || value.Length <= 1000 ? value : value[..1000];
}
