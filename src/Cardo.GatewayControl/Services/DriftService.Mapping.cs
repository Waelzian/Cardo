using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class DriftService
{
    private async Task<string> ConvergenceStateAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .Select(x => new { x.TargetReleaseId, x.AppliedReleaseId })
            .FirstOrDefaultAsync(cancellationToken);

        return deployment is not null
               && deployment.TargetReleaseId is not null
               && deployment.TargetReleaseId == deployment.AppliedReleaseId
            ? "converged"
            : "pending";
    }

    private DriftReportResponse ToResponse(DriftReport report, string convergence)
        => new(
            report.Id,
            report.DeploymentId,
            report.ReleaseId,
            report.Status,
            report.DetectedAt,
            report.ResolvedAt,
            report.Summary,
            ParseItems(report.Items, envContext),
            convergence);

    private static IReadOnlyList<DriftItemResponse> ParseItems(string json, IEnvironmentContext envContext)
    {
        try
        {
            var items = (JsonNode.Parse(json) as JsonArray ?? [])
                .OfType<JsonObject>()
                .Select(x => new DriftItemResponse(
                    x["kind"]?.GetValue<string>() ?? string.Empty,
                    x["resourceId"]?.GetValue<string>() ?? string.Empty,
                    x["type"]?.GetValue<string>() ?? string.Empty,
                    x["expectedHash"]?.GetValue<string>(),
                    x["observedHash"]?.GetValue<string>(),
                    x["modifiedIndex"]?.GetValue<long>(),
                    Guid.TryParse(x["environmentId"]?.GetValue<string>(), out var envId) ? envId : null))
                .ToList();

            if (envContext.IsResolved && !envContext.IsPlatformAdmin)
            {
                return items.Where(x => x.EnvironmentId == envContext.EnvironmentId).ToList();
            }

            return items;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            // 旧数据/损坏数据里的字段类型不符时按空列表降级，不能让列表接口 500。
            return [];
        }
    }

    private Task WriteAuditAsync(
        string action,
        Guid deploymentId,
        string? detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            null,
            null,
            "gateway_deployment",
            deploymentId.ToString(),
            // 审计 detail 是 jsonb；漂移摘要必须序列化后写入，不能直接存纯文本。
            detail is null ? null : JsonSerializer.Serialize(new { summary = detail }),
            null,
            cancellationToken);
}
