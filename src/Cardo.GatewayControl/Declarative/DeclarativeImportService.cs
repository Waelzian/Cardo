using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Declarative;

/// <summary>
/// 声明式导入：dry-run 校验格式/引用/密钥/schema 与冲突；只把原生 kind 采纳为原生资源，
/// 受管 kind 仅比对与阻断，不覆盖业务模型或已发布配置。
/// </summary>
public sealed partial class DeclarativeImportService(
    CardoDbContext db,
    IGatewayDataPlane plane,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    NativeResourceService nativeResources,
    AuditEventWriter audit,
    ILogger<DeclarativeImportService> logger)
{
    public async Task<DeclarativeImportResponse> ImportAsync(
        Guid deploymentId,
        DeclarativeImportRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var mode = request.Mode == "adopt-native" ? "adopt-native" : "validate";

        // 先按字节判大小再解析，避免为超大文档分配 JsonNode 树。
        if (Encoding.UTF8.GetByteCount(request.Document) > DeclarativeFormat.MaxBytes)
        {
            throw BusinessErrorException.Invalid("declarative_too_large", "文档超过 8 MB。");
        }

        var document = ParseDocument(request.Document);

        if (document["_cardo"] is not JsonObject metadata
            || !TryReadString(metadata["format"], out var format)
            || format != DeclarativeFormat.Format
            || !TryReadInt(metadata["formatVersion"], out var formatVersion)
            || formatVersion != DeclarativeFormat.Version)
        {
            throw BusinessErrorException.Invalid("declarative_invalid", "文档格式或版本不支持。");
        }

        var checksum = TryReadString(metadata["checksum"], out var value) ? value : null;

        if (!string.Equals(checksum, DeclarativeCodec.ComputeChecksum(document), StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("declarative_invalid", "校验和不匹配，文件可能被修改。");
        }

        var warnings = new List<string>();
        var items = new List<DeclarativeItemResult>();
        var source = metadata["source"] as JsonObject;
        var converged = source is not null && TryReadBool(source["converged"], out var convergedValue)
            ? convergedValue
            : true;

        if (!converged && !request.AllowUnconverged)
        {
            throw BusinessErrorException.Conflict(
                "not_converged",
                "文档来自未收敛的发布；请先收敛源部署或显式允许导入未收敛配置。");
        }

        if (!converged)
        {
            warnings.Add("文档来自未收敛的发布，导入结果可能不完整。");
        }

        if (mode == "adopt-native" && !deployment.NativeResourcesEnabled)
        {
            throw BusinessErrorException.Conflict(
                "native_disabled",
                "该部署未启用原生资源，无法采纳声明式资源。");
        }

        var snapshotHashes = await LoadManagedHashesAsync(deployment.Id, cancellationToken);
        var natives = await db.GatewayNativeResources
            .AsNoTracking()
            .Where(x => x.DeploymentId == deployment.Id)
            .ToDictionaryAsync(
                x => $"{x.Kind}:{x.ResourceId}",
                x => x,
                StringComparer.Ordinal,
                cancellationToken);

        var secretInputs = (request.Secrets ?? [])
            .GroupBy(x => $"{x.Kind}:{x.ResourceId}", StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<DeclarativeSecretInput>)x.ToList(), StringComparer.Ordinal);

        var adoptPlans = new List<AdoptPlan>();
        var referenceSets = BuildReferenceSets(document, snapshotHashes.Keys, natives.Keys);
        var (httpPlugins, streamPlugins) = await LoadLivePluginsAsync(deployment, cancellationToken, warnings);

        foreach (var section in DeclarativeFormat.Sections)
        {
            var array = document[section] as JsonArray;

            if (array is null)
            {
                continue;
            }

            var snapshotKind = DeclarativeFormat.SnapshotKindForSection(section);

            foreach (var node in array)
            {
                if (node is not JsonObject body || snapshotKind is null)
                {
                    items.Add(new DeclarativeItemResult(section, "?", "invalid", "declarative_invalid"));
                    continue;
                }

                var id = ReadId(section, body);

                if (id is null)
                {
                    items.Add(new DeclarativeItemResult(section, "?", "invalid", "missing_id"));
                    continue;
                }

                foreach (var credential in ReadCredentials(section, id, body))
                {
                    EvaluateManaged(
                        "consumers.credentials",
                        SnapshotResourceKinds.Credential,
                        credential.Key,
                        credential.Value,
                        snapshotHashes,
                        items);
                }

                var hash = ComparableHash(body);

                if (DeclarativeFormat.NativeSections.TryGetValue(section, out var nativeKind))
                {
                    EvaluateNative(
                        section,
                        nativeKind,
                        id,
                        body,
                        hash,
                        natives,
                        request.OverwriteNative,
                        items,
                        adoptPlans);
                    continue;
                }

                EvaluateManaged(section, snapshotKind, id, body, snapshotHashes, items, precomputedHash: hash);
            }
        }

        foreach (var plan in adoptPlans)
        {
            ValidateReferences(plan, referenceSets, items);
        }

        ApplySecrets(adoptPlans, secretInputs, items);

        if (adoptPlans.Count > 0)
        {
            await ValidateAdoptPlans(deployment, adoptPlans, httpPlugins, streamPlugins, items, cancellationToken);
        }

        var counts = new DeclarativeImportCounts(
            items.Count,
            items.Count(x => x.Action == "unchanged"),
            items.Count(x => x.Action == "adopt"),
            items.Count(x => x.Action == "conflict"),
            items.Count(x => x.Action == "invalid"));
        var canApply = counts.Conflict == 0 && counts.Invalid == 0 && mode == "adopt-native";

        if (request.DryRun || mode == "validate")
        {
            return new DeclarativeImportResponse(mode, request.DryRun, canApply, counts, items, warnings);
        }

        if (!canApply)
        {
            throw BusinessErrorException.Conflict(
                "import_has_blocking",
                "导入存在阻断项；请先处理冲突或无效资源。");
        }

        var applied = 0;

        foreach (var plan in adoptPlans.Where(x => x.Action == "adopt"))
        {
            if (plan.Existing is not null)
            {
                var existing = await nativeResources.GetAsync(
                    deployment.Id,
                    plan.NativeKind,
                    plan.ResourceId,
                    cancellationToken);

                await nativeResources.UpdateAsync(
                    deployment.Id,
                    plan.NativeKind,
                    plan.ResourceId,
                    new UpdateNativeResourceRequest(
                        plan.Body,
                        plan.SecretFields,
                        true,
                        existing.Version),
                    actor,
                    cancellationToken);
            }
            else
            {
                await nativeResources.CreateAsync(
                    deployment.Id,
                    new CreateNativeResourceRequest(
                        plan.NativeKind,
                        plan.ResourceId,
                        plan.Body,
                        plan.SecretFields,
                        true),
                    actor,
                    cancellationToken);
            }

            applied++;
        }

        await audit.WriteAsync(
            "gateway.declarative.imported",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                adopted = applied,
                unchanged = counts.Unchanged,
                conflicts = counts.Conflict,
                checksum,
            }),
            actor.IpAddress,
            cancellationToken);

        return new DeclarativeImportResponse(mode, request.DryRun, true, counts, items, warnings);
    }
}
