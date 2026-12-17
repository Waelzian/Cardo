using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Observability.Contracts;

namespace Cardo.Observability.GatewayLogs;

public sealed partial class ObserverGatewayLogStore
{
    private static (List<GatewayLogRow> Rows, List<string> Warnings) ParseRows(string body)
    {
        var rows = new List<GatewayLogRow>();
        var warnings = new List<string>();
        var skipped = 0;

        foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var occurredAt = ReadTime(root, "occurred_at") ?? ReadTime(root, "_time");
                if (occurredAt is null)
                {
                    skipped++;
                    continue;
                }

                var path = ReadStr(root, "path");
                if (string.IsNullOrEmpty(path))
                {
                    path = ReadStr(root, "_msg");
                }

                var id = ReadStr(root, "id");
                if (string.IsNullOrEmpty(id))
                {
                    id = FallbackId(line, occurredAt.Value);
                }

                rows.Add(new GatewayLogRow(
                    id,
                    occurredAt.Value,
                    ReadStr(root, "gateway_id"),
                    ReadStr(root, "route_id"),
                    ReadStr(root, "event_type"),
                    ReadStr(root, "plane"),
                    ReadStr(root, "result"),
                    ReadStr(root, "reason"),
                    (int)ReadLong(root, "status"),
                    ReadStr(root, "method"),
                    path,
                    ReadStr(root, "client_id"),
                    ReadStr(root, "subject"),
                    ReadStr(root, "token_hash_prefix"),
                    ReadStr(root, "refresh"),
                    ReadLong(root, "latency_ms"),
                    ReadDouble(root, "sample_rate", 1.0),
                    ReadLong(root, "window_count"),
                    ReadLong(root, "suppressed"),
                    ReadStr(root, "request_id"),
                    ReadStr(root, "coverage"),
                    ReadStr(root, "details")));
            }
            catch (JsonException)
            {
                skipped++;
            }
        }

        if (skipped > 0)
        {
            warnings.Add($"有 {skipped} 行网关日志缺少有效时间或不是合法 JSON，已跳过。");
        }

        return (rows, warnings);
    }

    private static string FallbackId(string line, DateTimeOffset occurredAt)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(line));
        return occurredAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)
               + "-" + Convert.ToHexString(bytes.AsSpan(0, 8)).ToLowerInvariant();
    }

    private static string ReadStr(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? string.Empty
            : string.Empty;

    private static DateTimeOffset? ReadTime(JsonElement root, string name)
        => root.TryGetProperty(name, out var v)
           && v.ValueKind == JsonValueKind.String
           && DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt)
            ? dt
            : null;

    private static long ReadLong(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var v))
        {
            return 0;
        }
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n))
        {
            return n;
        }
        if (v.ValueKind == JsonValueKind.String
            && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }
        return 0;
    }

    private static double ReadDouble(JsonElement root, string name, double fallback)
    {
        if (!root.TryGetProperty(name, out var v))
        {
            return fallback;
        }
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n))
        {
            return n;
        }
        if (v.ValueKind == JsonValueKind.String
            && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }
        return fallback;
    }
}
