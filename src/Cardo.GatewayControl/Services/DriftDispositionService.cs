using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 漂移逐项处置与修复。接受/忽略按观测哈希抑制；修复对受管项触发对账重新下发，
/// 对孤儿项只允许显式删除，避免一键清空外部资源。
/// </summary>
public sealed class DriftDispositionService(
    CardoDbContext db,
    ReconcileService reconcile,
    DeploymentCredentialStore credentials,
    IGatewayDataPlane apisix,
    ClusterLeaseStore leases,
    AuditEventWriter audit,
    IClock clock)
{
    private static readonly TimeSpan DefaultIgnoreLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan MaxIgnoreLifetime = TimeSpan.FromDays(30);

    public async Task<IReadOnlyList<DriftDispositionResponse>> ListAsync(
        Guid deploymentId,
        bool? active,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var source = db.DriftDispositions.Where(x => x.DeploymentId == deploymentId);

        if (active == true)
        {
            source = source.Where(x => x.RevokedAt == null && (x.ExpiresAt == null || x.ExpiresAt > now));
        }
        else if (active == false)
        {
            source = source.Where(x => x.RevokedAt != null || (x.ExpiresAt != null && x.ExpiresAt <= now));
        }

        var rows = await source
            .OrderByDescending(x => x.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);

        return rows.Select(ToResponse).ToList();
    }

    public async Task<DriftDispositionResponse> CreateAsync(
        Guid deploymentId,
        CreateDriftDispositionRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (!DriftDispositionActions.IsValid(request.Action))
        {
            throw BusinessErrorException.Invalid("invalid_action", "处置动作必须是 accept 或 ignore。");
        }

        var item = await FindOpenItemAsync(deploymentId, request, cancellationToken);
        var now = clock.UtcNow;
        DateTimeOffset? expiresAt = null;

        if (request.Action == DriftDispositionActions.Ignore)
        {
            expiresAt = request.ExpiresAt ?? now.Add(DefaultIgnoreLifetime);

            if (expiresAt <= now || expiresAt > now.Add(MaxIgnoreLifetime))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_expiry",
                    "忽略期限必须在当前时间之后且不超过 30 天。");
            }
        }

        var existing = await db.DriftDispositions.FirstOrDefaultAsync(
            x => x.DeploymentId == deploymentId
                 && x.Kind == item.Kind
                 && x.ResourceId == item.ResourceId
                 && x.ItemType == item.Type
                 && x.ObservedHash == item.Hash
                 && x.Action == request.Action
                 && x.RevokedAt == null,
            cancellationToken);

        if (existing is null)
        {
            existing = new DriftDisposition
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deploymentId,
                Kind = item.Kind,
                ResourceId = item.ResourceId,
                ItemType = item.Type,
                ObservedHash = item.Hash,
                Action = request.Action,
                CreatedAt = now,
                CreatedBy = actor.Id,
                CreatedByName = actor.Name,
            };
            db.DriftDispositions.Add(existing);
        }

        existing.Note = GatewayValidation.OptionalText(request.Note, 500, "处置说明");
        existing.ExpiresAt = expiresAt;

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.drift.disposition.created",
            actor.Id,
            actor.Name,
            "gateway_drift_disposition",
            existing.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = deploymentId,
                kind = existing.Kind,
                resource_id = existing.ResourceId,
                item_type = existing.ItemType,
                action = existing.Action,
                expires_at = expiresAt,
            }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(existing);
    }

    public async Task<DriftDispositionResponse> RevokeAsync(
        Guid deploymentId,
        Guid dispositionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var disposition = await db.DriftDispositions.FirstOrDefaultAsync(
                             x => x.Id == dispositionId && x.DeploymentId == deploymentId,
                             cancellationToken)
                         ?? throw BusinessErrorException.NotFound("漂移处置");

        if (disposition.RevokedAt is null)
        {
            disposition.RevokedAt = clock.UtcNow;
            disposition.RevokedBy = actor.Id;
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "gateway.drift.disposition.revoked",
                actor.Id,
                actor.Name,
                "gateway_drift_disposition",
                disposition.Id.ToString(),
                JsonSerializer.Serialize(new { deployment_id = deploymentId }),
                actor.IpAddress,
                cancellationToken);
        }

        return ToResponse(disposition);
    }

    public async Task<DriftFixResponse> FixAsync(
        Guid deploymentId,
        FixDriftItemRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.FixDrift);

        var item = await FindOpenItemAsync(deploymentId, request, cancellationToken);

        if (request.ItemType == DriftItemTypes.Orphan)
        {
            if (!request.DeleteOrphan)
            {
                throw BusinessErrorException.Conflict(
                    "fix_not_supported",
                    "孤儿资源需要显式确认删除，避免误删外部资源。");
            }

            if (!ApisixResourceKinds.PathSafe(item.Kind))
            {
                throw BusinessErrorException.Invalid("fix_not_supported", "该资源类型不支持直接删除。");
            }

            var keys = await credentials.FindAsync(deploymentId, cancellationToken)
                       ?? throw BusinessErrorException.Conflict("credential_missing", "该部署缺少可用凭据。");

            // 删除远端资源必须与发布/收敛互斥，否则可能删掉在途发布刚写入的资源。
            var leaseOwner = $"drift-fix:{Guid.CreateVersion7()}";

            if (!await leases.TryAcquireAsync(deploymentId, leaseOwner, cancellationToken))
            {
                throw BusinessErrorException.Conflict(
                    "deployment_busy",
                    "该网关正在发布、收敛或检查漂移，请稍后重试。");
            }

            try
            {
                var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
                var result = await apisix.DeleteResourceAsync(
                    connection,
                    item.Kind,
                    item.ResourceId,
                    cancellationToken);

                if (!result.Ok)
                {
                    throw BusinessErrorException.Conflict(
                        "delete_failed",
                        result.Error ?? "删除外部资源失败。");
                }
            }
            finally
            {
                await leases.ReleaseAsync(deploymentId, leaseOwner, CancellationToken.None);
            }

            await audit.WriteAsync(
                "gateway.drift.item.deleted",
                actor.Id,
                actor.Name,
                "gateway_deployment",
                deploymentId.ToString(),
                JsonSerializer.Serialize(new { kind = item.Kind, resource_id = item.ResourceId }),
                actor.IpAddress,
                cancellationToken);

            return new DriftFixResponse(true, "delete", null, null);
        }

        // 受管项重新下发：走对账（幂等，按 target 快照恢复），不推进 applied_release_id。
        var run = await reconcile.ReconcileAsync(deploymentId, actor, cancellationToken);

        await audit.WriteAsync(
            "gateway.drift.item.fixed",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new
            {
                kind = item.Kind,
                resource_id = item.ResourceId,
                run_id = run.Id,
                run_status = run.Status,
            }),
            actor.IpAddress,
            cancellationToken);

        return new DriftFixResponse(true, "reconcile", run.Status, run.ErrorSummary);
    }

    private async Task<OpenDriftItem> FindOpenItemAsync(
        Guid deploymentId,
        CreateDriftDispositionRequest request,
        CancellationToken cancellationToken)
    {
        var item = await FindOpenItemAsync(
            deploymentId,
            request.Kind,
            request.ResourceId,
            request.ItemType,
            request.ObservedHash,
            cancellationToken);

        return item;
    }

    private async Task<OpenDriftItem> FindOpenItemAsync(
        Guid deploymentId,
        FixDriftItemRequest request,
        CancellationToken cancellationToken)
        => await FindOpenItemAsync(
            deploymentId,
            request.Kind,
            request.ResourceId,
            request.ItemType,
            request.ObservedHash,
            cancellationToken);

    private async Task<OpenDriftItem> FindOpenItemAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        string itemType,
        string observedHash,
        CancellationToken cancellationToken)
    {
        var report = await db.DriftReports
                         .FirstOrDefaultAsync(
                             x => x.DeploymentId == deploymentId && x.Status == DriftReportStatuses.Open,
                             cancellationToken)
                     ?? throw BusinessErrorException.Conflict("drift_absent", "当前没有待处置的漂移。");

        var items = ParseItems(report.Items);
        var match = items.FirstOrDefault(x =>
            x.Kind == kind
            && x.ResourceId == resourceId
            && x.Type == itemType
            && x.Hash == observedHash);

        // 观测哈希已变化：处置必须基于最新报告，避免误抑制新改动。
        return match ?? throw BusinessErrorException.Conflict(
            "drift_item_stale",
            "漂移项已变化，请刷新后重试。");
    }

    private static List<OpenDriftItem> ParseItems(string json)
    {
        try
        {
            return (JsonNode.Parse(json) as JsonArray ?? [])
                .OfType<JsonObject>()
                .Select(x => new OpenDriftItem(
                    x["kind"]?.GetValue<string>() ?? string.Empty,
                    x["resourceId"]?.GetValue<string>() ?? string.Empty,
                    x["type"]?.GetValue<string>() ?? string.Empty,
                    DriftService.EffectiveHash(x)))
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static DriftDispositionResponse ToResponse(DriftDisposition x)
        => new(
            x.Id,
            x.DeploymentId,
            x.Kind,
            x.ResourceId,
            x.ItemType,
            x.ObservedHash,
            x.Action,
            x.Note,
            x.ExpiresAt,
            x.CreatedAt,
            x.CreatedByName,
            x.RevokedAt);

    private sealed record OpenDriftItem(string Kind, string ResourceId, string Type, string Hash);
}
