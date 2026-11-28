using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Declarative;

/// <summary>
/// 声明式导出：把 target/applied 快照写成 APISIX 原生分区 JSON/YAML。
/// 密钥替换为引用标记并在 <c>_cardo.secrets</c> 列出路径；不导出明文。
/// </summary>
public sealed class DeclarativeExportService(CardoDbContext db, IClock clock)
{
    public async Task<JsonObject> ExportAsync(
        Guid deploymentId,
        string source,
        bool allowUnconverged,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .Include(x => x.Environment)
                             .AsNoTracking()
                             .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        if (deployment.TargetReleaseId != deployment.AppliedReleaseId && !allowUnconverged)
        {
            throw BusinessErrorException.Conflict(
                "not_converged",
                "目标发布尚未收敛；请先收敛或显式允许导出未收敛配置。");
        }

        var releaseId = source == "applied" ? deployment.AppliedReleaseId : deployment.TargetReleaseId;

        if (releaseId is not { } id)
        {
            throw BusinessErrorException.Conflict("no_release", "该部署还没有可导出的发布。");
        }

        var release = await db.GatewayReleases
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("发布");

        if (release.SnapshotId is not { } snapshotId)
        {
            throw BusinessErrorException.Conflict("no_snapshot", "发布没有快照。");
        }

        var resources = await db.SnapshotResources
            .AsNoTracking()
            .Where(x => x.SnapshotId == snapshotId)
            .ToListAsync(cancellationToken);
        var secrets = await db.SnapshotSecrets
            .AsNoTracking()
            .Where(x => x.SnapshotId == snapshotId)
            .ToListAsync(cancellationToken);

        var secretsByResource = secrets
            .GroupBy(x => ApisixObservedReaderKey(x.Kind, x.ResourceId))
            .ToDictionary(
                x => x.Key,
                x => (IReadOnlyList<SnapshotSecret>)x.ToList(),
                StringComparer.Ordinal);

        var sections = DeclarativeFormat.Sections.ToDictionary(
            section => section,
            _ => new JsonArray(),
            StringComparer.Ordinal);
        var consumers = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var secretRefs = new JsonArray();

        foreach (var resource in resources
                     .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                     .ThenBy(x => x.ResourceId, StringComparer.Ordinal))
        {
            JsonObject body;

            try
            {
                body = JsonNode.Parse(resource.Body) as JsonObject ?? new JsonObject();
            }
            catch (JsonException)
            {
                // 损坏快照由编译/对账报告；导出跳过该项，避免整个文件失败。
                continue;
            }

            StripCardoFields(body);

            if (resource.Kind == SnapshotResourceKinds.Credential)
            {
                var parts = resource.ResourceId.Split('/', 2);

                if (parts.Length != 2 || !consumers.TryGetValue(parts[0], out var consumer))
                {
                    continue;
                }

                body["id"] ??= parts[1];
                ApplySecretRefs(resource, body, secretsByResource, secretRefs);

                if (consumer["credentials"] is not JsonArray credentials)
                {
                    credentials = new JsonArray();
                    consumer["credentials"] = credentials;
                }

                credentials.Add(body);
                continue;
            }

            var section = DeclarativeFormat.SectionForSnapshotKind(resource.Kind);

            if (section is null)
            {
                continue;
            }

            if (resource.Kind == SnapshotResourceKinds.Consumer)
            {
                body["username"] ??= resource.ResourceId;
                ApplySecretRefs(resource, body, secretsByResource, secretRefs);
                consumers[resource.ResourceId] = body;
                sections[section].Add(body);
                continue;
            }

            body["id"] ??= resource.ResourceId;
            ApplySecretRefs(resource, body, secretsByResource, secretRefs);
            sections[section].Add(body);
        }

        var document = new JsonObject
        {
            ["_cardo"] = new JsonObject
            {
                ["format"] = DeclarativeFormat.Format,
                ["formatVersion"] = DeclarativeFormat.Version,
                ["deployment"] = new JsonObject
                {
                    ["id"] = deployment.Id.ToString(),
                    ["name"] = deployment.Name,
                    ["environment"] = deployment.Environment?.Name,
                },
                ["source"] = new JsonObject
                {
                    ["releaseId"] = release.Id.ToString(),
                    ["snapshotVersion"] = release.Version,
                    ["scope"] = release.Scope,
                    ["converged"] = deployment.TargetReleaseId == deployment.AppliedReleaseId,
                },
                ["generatedAt"] = clock.UtcNow,
                ["secrets"] = secretRefs,
            },
        };

        foreach (var section in DeclarativeFormat.Sections)
        {
            document[section] = sections[section];
        }

        var checksum = DeclarativeCodec.ComputeChecksum(document);

        if (Encoding.UTF8.GetByteCount(DeclarativeCodec.ToJson(document)) > DeclarativeFormat.MaxBytes)
        {
            throw BusinessErrorException.Conflict(
                "declarative_too_large",
                "声明式导出超过 8 MB；请拆分部署或改用面板备份。");
        }

        ((JsonObject)document["_cardo"]!)["checksum"] = checksum;
        return document;
    }

    private static void ApplySecretRefs(
        SnapshotResource resource,
        JsonObject body,
        IReadOnlyDictionary<string, IReadOnlyList<SnapshotSecret>> secretsByResource,
        JsonArray secretRefs)
    {
        if (!secretsByResource.TryGetValue(
                ApisixObservedReaderKey(resource.Kind, resource.ResourceId),
                out var secrets))
        {
            return;
        }

        foreach (var secret in secrets)
        {
            try
            {
                SecretPaths.Set(body, secret.FieldPath, DeclarativeFormat.SecretMarker);
                secretRefs.Add(new JsonObject
                {
                    ["kind"] = resource.Kind,
                    ["resourceId"] = resource.ResourceId,
                    ["fieldPath"] = secret.FieldPath,
                });
            }
            catch (InvalidOperationException)
            {
                // 字段路径与当前 body 不匹配时跳过，避免导出失败；预检/发布仍会校验。
            }
        }
    }

    private static void StripCardoFields(JsonObject body)
    {
        body.Remove("labels");
        body.Remove("_meta");
        body.Remove("create_time");
        body.Remove("update_time");
    }

    private static string ApisixObservedReaderKey(string kind, string resourceId) => $"{kind}:{resourceId}";
}
