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

public sealed partial class ReleaseApplier
{
    /// <summary>
    /// 按 scope 持久化观测：全量替换；仅证书/仅凭据只替换对应 kind，其他资源保留。
    /// </summary>
    public async Task PersistObservedAsync(
        Guid deploymentId,
        string scope,
        IReadOnlyList<DesiredResource> desired,
        IReadOnlyDictionary<string, JsonNode> liveBodies,
        IReadOnlyDictionary<string, long?> liveIndexes,
        CancellationToken cancellationToken)
    {
        var existing = await db.ObservedResources
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var kinds = scope switch
        {
            ReleaseScopes.Certificates => new[] { SnapshotResourceKinds.Ssl },
            ReleaseScopes.Credentials => new[] { SnapshotResourceKinds.Credential },
            _ => null,
        };

        var replaced = existing
            .Where(x => kinds is null || kinds.Contains(x.Kind, StringComparer.Ordinal))
            .ToList();

        db.ObservedResources.RemoveRange(replaced);

        var now = clock.UtcNow;

        foreach (var resource in desired)
        {
            var key = ApisixObservedReader.Key(resource.Kind, resource.ResourceId);
            var body = liveBodies.GetValueOrDefault(key) ?? resource.Body;

            db.ObservedResources.Add(new ObservedResource
            {
                DeploymentId = deploymentId,
                Kind = resource.Kind,
                ResourceId = resource.ResourceId,
                Body = body.ToJsonString(),
                Hash = Compilation.ResourceNormalizer.Hash(body),
                ModifiedIndex = liveIndexes.GetValueOrDefault(key),
                ObservedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<WriteConfirmation> ConfirmAsync(
        Operation operation,
        ApisixConnection connection,
        PluginSchemaSet schemas,
        CancellationToken cancellationToken)
    {
        try
        {
            var live = await apisix.GetResourceAsync(
                connection,
                ApiKind(operation.Resource.Kind),
                operation.Resource.ResourceId,
                cancellationToken);

            if (operation.Action == ReleaseStepActions.Delete)
            {
                return live.StatusCode == 404
                    ? WriteConfirmation.Applied
                    : WriteConfirmation.NotApplied;
            }

            if (live.StatusCode == 404)
            {
                // 新建未落地；更新时目标已被删除，按未生效处理，交给补偿与后续对账。
                return WriteConfirmation.NotApplied;
            }

            if (!live.Ok || live.Value is null)
            {
                return WriteConfirmation.Unknown;
            }

            var sanitized = ObservedSanitizer.Sanitize(
                operation.Resource.Kind,
                live.Value,
                schemas.Select(operation.Resource.Kind == SnapshotResourceKinds.StreamRoute),
                operation.AfterSecrets.Select(x => x.FieldPath).ToList());

            if (operation.After is not null && ApisixVerification.MatchesManaged(operation.After, sanitized))
            {
                return WriteConfirmation.Applied;
            }

            return operation.Before is not null && ApisixVerification.MatchesManaged(operation.Before, sanitized)
                ? WriteConfirmation.NotApplied
                : WriteConfirmation.Unknown;
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            return WriteConfirmation.Unknown;
        }
    }

    private enum WriteConfirmation
    {
        Applied,
        NotApplied,
        Unknown,
    }

    private string? SealSecrets(IReadOnlyList<CompiledSecret>? secrets)
    {
        if (secrets is null || secrets.Count == 0)
        {
            return null;
        }

        var map = secrets.ToDictionary(x => x.FieldPath, x => x.Value, StringComparer.Ordinal);
        return protector.ProtectPluginSecret(JsonSerializer.Serialize(map));
    }
}
