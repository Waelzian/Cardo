using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Observability.Contracts;

namespace Cardo.Observability.GatewayLogs;

/// <summary>网关日志行 → 统一审计事件。</summary>
internal static class GatewayLogMapper
{
    internal static SecurityAuditEvent ToEvent(GatewayLogRow row)
    {
        var details = new JsonObject
        {
            ["gateway_id"] = NullIfEmpty(row.GatewayId),
            ["route_id"] = NullIfEmpty(row.RouteId),
            ["plane"] = NullIfEmpty(row.Plane),
            ["reason"] = NullIfEmpty(row.Reason),
            ["status"] = row.Status,
            ["method"] = NullIfEmpty(row.Method),
            ["path"] = NullIfEmpty(row.Path),
            ["client_id"] = NullIfEmpty(row.ClientId),
            ["subject"] = NullIfEmpty(row.Subject),
            ["token_hash_prefix"] = NullIfEmpty(row.TokenHashPrefix),
            ["refresh"] = NullIfEmpty(row.Refresh),
            ["latency_ms"] = row.LatencyMs,
            ["sample_rate"] = row.SampleRate,
            ["window_count"] = row.WindowCount,
            ["suppressed"] = row.Suppressed,
        };

        if (!string.IsNullOrWhiteSpace(row.Details))
        {
            try
            {
                details["raw"] = JsonNode.Parse(row.Details);
            }
            catch (JsonException)
            {
                details["raw"] = row.Details;
            }
        }

        return new SecurityAuditEvent(
            row.Id,
            row.OccurredAt,
            SecurityAuditSources.Gateway,
            SecurityAuditCategories.Auth,
            new SecurityAuditActor(
                NullIfEmpty(row.Subject) is not null ? "user" : "service",
                NullIfEmpty(row.Subject) ?? NullIfEmpty(row.ClientId) ?? "anonymous",
                null),
            row.EventType,
            new SecurityAuditTarget(
                string.IsNullOrWhiteSpace(row.RouteId) ? null : "route",
                NullIfEmpty(row.RouteId)),
            row.Result,
            NullIfEmpty(row.RequestId),
            string.IsNullOrWhiteSpace(row.Coverage) ? SecurityAuditCoverage.Sampled : row.Coverage,
            JsonSerializer.SerializeToElement(details));
    }

    private static string? NullIfEmpty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value;
}

internal sealed record GatewayLogRow(
    string Id,
    DateTimeOffset OccurredAt,
    string GatewayId,
    string RouteId,
    string EventType,
    string Plane,
    string Result,
    string Reason,
    int Status,
    string Method,
    string Path,
    string ClientId,
    string Subject,
    string TokenHashPrefix,
    string Refresh,
    long LatencyMs,
    double SampleRate,
    long WindowCount,
    long Suppressed,
    string RequestId,
    string Coverage,
    string Details);
