using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class DriftDispositionService
{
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
