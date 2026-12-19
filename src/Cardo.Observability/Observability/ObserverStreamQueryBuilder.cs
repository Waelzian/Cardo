using System.Text.RegularExpressions;

namespace Cardo.Observability.Observability;

public sealed record ObserverLogFilter(
    string? Source,
    string? Query,
    string? GatewayId,
    string? RouteId,
    string? ServerId,
    string? ContainerName,
    string? Level,
    string? StatusClass,
    string? ClientIp,
    string? TraceId);

internal static partial class ObserverStreamQueryBuilder
{
    internal static string BuildLogsFilter(ObserverLogFilter filter)
    {
        var parts = new List<string>(8);
        var baseSource = (filter.Source ?? string.Empty).Trim() switch
        {
            "gateway_log" => "source:gateway_log",
            "gateway_stream" => "source:gateway_stream",
            "container" => "source:container",
            _ => string.Empty,
        };
        if (baseSource.Length > 0) parts.Add(baseSource);

        AddExact(parts, "gateway_id", filter.GatewayId);
        AddExact(parts, "route_id", filter.RouteId);
        AddExact(parts, "server_id", filter.ServerId);
        AddExact(parts, "container_name", filter.ContainerName);
        AddExact(parts, "level", filter.Level);
        AddExact(parts, "client_ip", filter.ClientIp);
        AddExact(parts, "trace_id", filter.TraceId);

        switch ((filter.StatusClass ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "2xx":
                parts.Add("status:>=200 status:<300");
                break;
            case "3xx":
                parts.Add("status:>=300 status:<400");
                break;
            case "4xx":
                parts.Add("status:>=400 status:<500");
                break;
            case "5xx":
                parts.Add("status:>=500");
                break;
        }

        var keyword = EscapeTerm(filter.Query);
        if (keyword.Length > 0)
        {
            parts.Add($"\"{keyword}\"");
        }

        return parts.Count == 0 ? "*" : string.Join(" ", parts);
    }

    internal static bool IsValidTraceId(string? raw)
        => !string.IsNullOrWhiteSpace(raw) && TraceIdRegex().IsMatch(raw.Trim());

    private static void AddExact(List<string> parts, string field, string? raw)
    {
        var safe = EscapeTerm(raw);
        if (safe.Length > 0)
        {
            parts.Add($"{field}:\"{safe}\"");
        }
    }

    private static string EscapeTerm(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var cleaned = raw.Trim()
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Replace("|", " ")
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Trim();
        return cleaned.Length > 128 ? cleaned[..128] : cleaned;
    }

    [GeneratedRegex("^[0-9a-fA-F]{8,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex TraceIdRegex();
}
