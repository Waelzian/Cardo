using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Observability.Alerts;

public static partial class VmAlertWebhookEndpoints
{
    private static async Task PersistVmAlertAsync(
        CardoDbContext db,
        JsonElement item,
        AlertNotificationMessage message,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var labels = ReadStringMap(item, "labels");
        var alertName = labels.GetValueOrDefault("alertname") ?? "VmAlert";
        var kind = Truncate($"vmalert:{alertName}", 64);
        var subjectType = Truncate(message.SubjectType, 32);
        var subjectId = Truncate(message.SubjectName, 128);
        var severity = PlatformAlertSeverities.IsValid(message.Severity)
            ? message.Severity
            : PlatformAlertSeverities.Warning;
        var detail = item.GetRawText();

        var existing = await db.PlatformAlertEvents
            .FirstOrDefaultAsync(
                x => x.State == PlatformAlertStates.Firing
                     && x.Kind == kind
                     && x.SubjectType == subjectType
                     && x.SubjectId == subjectId,
                ct);

        if (message.Resolved)
        {
            if (existing is not null)
            {
                existing.State = PlatformAlertStates.Resolved;
                existing.ResolvedAt = message.ResolvedAt ?? now;
                existing.LastSeenAt = now;
                existing.Summary = Truncate(message.Summary, 500);
                existing.Detail = detail;
            }
            return;
        }

        if (existing is not null)
        {
            existing.Severity = severity;
            existing.Summary = Truncate(message.Summary, 500);
            existing.Detail = detail;
            existing.LastSeenAt = now;
            return;
        }

        db.PlatformAlertEvents.Add(new PlatformAlertEvent
        {
            Id = Guid.CreateVersion7(),
            Kind = kind,
            SubjectType = subjectType,
            SubjectId = subjectId,
            SubjectName = Truncate(message.SubjectName, 200),
            Severity = severity,
            State = PlatformAlertStates.Firing,
            Summary = Truncate(message.Summary, 500),
            Detail = detail,
            StartedAt = message.StartedAt,
            LastSeenAt = now,
            NotifiedAt = now,
        });
    }

    private static string Truncate(string value, int maxLen)
        => value.Length <= maxLen ? value : value[..maxLen];

    private static (string SubjectType, string SubjectName) ResolveSubject(
        Dictionary<string, string> labels,
        string fallback)
    {
        if (labels.TryGetValue("server_id", out var serverId) && !string.IsNullOrWhiteSpace(serverId))
        {
            return ("server", serverId);
        }

        if (labels.TryGetValue("gateway_id", out var gatewayId) && !string.IsNullOrWhiteSpace(gatewayId))
        {
            return ("gateway", gatewayId);
        }

        if (labels.TryGetValue("instance", out var instance) && !string.IsNullOrWhiteSpace(instance))
        {
            return ("instance", instance);
        }

        if (labels.TryGetValue("job", out var job) && !string.IsNullOrWhiteSpace(job))
        {
            return ("job", job);
        }

        return ("observer", fallback);
    }

    private static string NormalizeSeverity(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return AlertChannelSeverities.Warning;
        }

        var normalized = raw.Trim().ToLowerInvariant();
        return AlertChannelSeverities.IsValid(normalized) ? normalized : AlertChannelSeverities.Warning;
    }

    private static Dictionary<string, string> ReadStringMap(JsonElement root, string property)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!root.TryGetProperty(property, out var obj) || obj.ValueKind != JsonValueKind.Object)
        {
            return map;
        }

        foreach (var entry in obj.EnumerateObject())
        {
            if (entry.Value.ValueKind == JsonValueKind.String)
            {
                map[entry.Name] = entry.Value.GetString() ?? string.Empty;
            }
        }

        return map;
    }

    private static string? ReadString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static DateTimeOffset? ReadDateTime(JsonElement root, string property)
        => root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
           && DateTimeOffset.TryParse(value.GetString(), out var parsed)
            ? parsed
            : null;

    private static bool IsAuthorized(string authorizationHeader, string expectedToken)
    {
        if (!authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var presented = authorizationHeader[7..].Trim();
        var left = SHA256.HashData(Encoding.UTF8.GetBytes(presented));
        var right = SHA256.HashData(Encoding.UTF8.GetBytes(expectedToken));
        return CryptographicOperations.FixedTimeEquals(left, right);
    }
}
