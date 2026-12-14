using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Observability.Contracts;

namespace Cardo.Observability.GatewayLogs;

/// <summary>ClickHouse JSONEachRow → 统一审计事件；不在这里拼接 SQL。</summary>
internal static class GatewayLogMapper
{
    internal static List<GatewayLogRow> ParseRows(string body)
    {
        var rows = new List<GatewayLogRow>();

        foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;

            rows.Add(new GatewayLogRow(
                ReadString(root, "id"),
                DateTimeOffset.FromUnixTimeMilliseconds(ReadInt64(root, "occurred_at_ms")),
                ReadString(root, "gateway_id"),
                ReadString(root, "route_id"),
                ReadString(root, "event_type"),
                ReadString(root, "plane"),
                ReadString(root, "result"),
                ReadString(root, "reason"),
                (int)ReadInt64(root, "status"),
                ReadString(root, "method"),
                ReadString(root, "path"),
                ReadString(root, "client_id"),
                ReadString(root, "subject"),
                ReadString(root, "token_hash_prefix"),
                ReadString(root, "refresh"),
                ReadInt64(root, "latency_ms"),
                ReadDouble(root, "sample_rate"),
                ReadInt64(root, "window_count"),
                ReadInt64(root, "suppressed"),
                ReadString(root, "request_id"),
                ReadString(root, "coverage"),
                ReadString(root, "details")));
        }

        return rows;
    }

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

    private static string ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static long ReadInt64(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            return number;
        }

        // ClickHouse JSONEachRow 默认把 64 位整数输出为带引号的字符串。
        if (value.ValueKind == JsonValueKind.String
            && long.TryParse(
                value.GetString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var text))
        {
            return text;
        }

        return 0;
    }

    private static double ReadDouble(JsonElement root, string name)
        => root.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetDouble(out var parsed)
            ? parsed
            : 0;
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
