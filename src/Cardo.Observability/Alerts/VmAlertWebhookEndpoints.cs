using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Observability.Infrastructure;
using Cardo.Platform.Notifications;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Alerts;

/// <summary>
/// 接收 vmalert / Alertmanager 格式的告警推送并转发到已配置的多渠道告警通知器。
/// </summary>
public static class VmAlertWebhookEndpoints
{
    public static void MapVmAlertWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/internal/alerts/vmalert", ReceiveAsync)
            .AllowAnonymous();
    }

    private static async Task<IResult> ReceiveAsync(
        HttpContext context,
        IOptionsMonitor<GatewayLogStoreOptions> logStoreOptions,
        AlertChannelDispatcher dispatcher,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var expected = logStoreOptions.CurrentValue.BearerToken?.Trim() ?? string.Empty;
        if (expected.Length == 0 || !IsAuthorized(context.Request.Headers.Authorization.ToString(), expected))
        {
            return Results.Unauthorized();
        }

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return Results.BadRequest(new { code = "invalid_json", message = "无效的告警 JSON 载荷。" });
        }

        using (document)
        {
            if (!TryExtractAlerts(document.RootElement, out var alerts))
            {
                return Results.BadRequest(new { code = "invalid_payload", message = "期望告警数组或包含 alerts 的对象。" });
            }

            var logger = loggerFactory.CreateLogger("VmAlertWebhook");
            var now = DateTimeOffset.UtcNow;
            var dispatched = 0;
            var failures = new List<string>();

            foreach (var item in alerts)
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var message = MapAlert(item, now);
                var result = await dispatcher.DispatchAsync(message, cancellationToken);
                dispatched += result.Attempted;
                if (result.Errors.Count > 0)
                {
                    failures.AddRange(result.Errors);
                }
            }

            if (failures.Count > 0)
            {
                logger.LogWarning("vmalert 告警部分渠道发送失败：{Errors}", string.Join("；", failures));
            }

            return Results.Ok(new
            {
                received = alerts.Count,
                attempted = dispatched,
                errors = failures,
            });
        }
    }

    private static bool TryExtractAlerts(JsonElement root, out List<JsonElement> alerts)
    {
        alerts = [];

        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in root.EnumerateArray())
            {
                alerts.Add(element);
            }
            return true;
        }

        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("alerts", out var nested)
            && nested.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in nested.EnumerateArray())
            {
                alerts.Add(element);
            }
            return true;
        }

        return false;
    }

    private static AlertNotificationMessage MapAlert(JsonElement item, DateTimeOffset now)
    {
        var labels = ReadStringMap(item, "labels");
        var annotations = ReadStringMap(item, "annotations");

        var alertName = labels.GetValueOrDefault("alertname") ?? "VmAlert";
        var severity = NormalizeSeverity(labels.GetValueOrDefault("severity"));
        var status = ReadString(item, "status");
        var startsAt = ReadDateTime(item, "startsAt") ?? now;
        var endsAt = ReadDateTime(item, "endsAt");

        var resolved = string.Equals(status, "resolved", StringComparison.OrdinalIgnoreCase)
                       || (endsAt is { Year: > 1 } end && end <= now);

        var summary = annotations.GetValueOrDefault("summary")
                      ?? annotations.GetValueOrDefault("description")
                      ?? alertName;

        var (subjectType, subjectName) = ResolveSubject(labels, alertName);
        var title = resolved ? $"[Cardo] 告警恢复：{summary}" : $"[Cardo] 告警触发：{summary}";

        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["告警规则"] = alertName,
        };
        if (labels.TryGetValue("job", out var job) && !string.IsNullOrWhiteSpace(job))
        {
            fields["任务"] = job;
        }
        if (labels.TryGetValue("instance", out var instance) && !string.IsNullOrWhiteSpace(instance))
        {
            fields["实例"] = instance;
        }

        return new AlertNotificationMessage(
            EventKind: resolved ? "alert.resolved" : "alert.fired",
            Severity: severity,
            Title: title,
            Summary: summary,
            SubjectType: subjectType,
            SubjectName: subjectName,
            Resolved: resolved,
            StartedAt: startsAt,
            ResolvedAt: resolved ? (endsAt is { Year: > 1 } ? endsAt : now) : null,
            Fields: fields,
            Detail: item.Clone());
    }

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
