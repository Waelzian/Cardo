using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cardo.Observability.Contracts;
using Cardo.Observability.SecurityAudit;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 身份与登录审计源：用 IdP 内部服务令牌调用 /api/internal/audit/logs。
/// 浏览器令牌不透传；原样保留 IdP 的游标、coverage 与 warnings。
/// </summary>
public sealed class IdpAuditSource(IdpProxyClient idp) : IIdentityAuditSource
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<SecurityAuditPage> QueryAsync(
        SecurityAuditQuery query,
        CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["from"] = query.From.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["to"] = query.To.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["limit"] = query.Limit.ToString(CultureInfo.InvariantCulture),
        };

        Add(parameters, "cursor", query.Cursor);
        Add(parameters, "action", query.Action);
        Add(parameters, "actor_id", query.ActorId?.ToString());
        Add(parameters, "result", query.Result);
        Add(parameters, "category", query.Category);
        Add(parameters, "request_id", query.RequestId);

        var path = QueryHelpers.AddQueryString("/api/internal/audit/logs", parameters);

        using var response = await idp.SendServiceAsync(
            HttpMethod.Get,
            path,
            null,
            null,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new BusinessErrorException(
                503,
                "idp_unavailable",
                "身份审计服务暂不可用。");
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var envelope = JsonSerializer.Deserialize<IdpAuditEnvelope>(body, JsonOptions)
                       ?? throw new BusinessErrorException(
                           503,
                           "idp_unavailable",
                           "身份审计响应无效。");

        return new SecurityAuditPage(
            SecurityAuditSources.Identity,
            envelope.SchemaVersion,
            envelope.Items.Select(ToEvent).ToList(),
            envelope.NextCursor,
            envelope.HasMore,
            string.IsNullOrWhiteSpace(envelope.Coverage)
                ? SecurityAuditCoverage.Complete
                : envelope.Coverage,
            envelope.RetentionDays,
            envelope.Warnings);
    }

    public async Task<SecurityAuditSourceStatus> ProbeAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var path = QueryHelpers.AddQueryString("/api/internal/audit/logs", new Dictionary<string, string?>
        {
            ["from"] = now.AddMinutes(-1).UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["to"] = now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["limit"] = "1",
        });

        try
        {
            using var response = await idp.SendServiceAsync(
                HttpMethod.Get,
                path,
                null,
                null,
                cancellationToken);

            return new SecurityAuditSourceStatus(
                SecurityAuditSources.Identity,
                response.IsSuccessStatusCode,
                SecurityAuditCoverage.Complete,
                365,
                response.IsSuccessStatusCode ? null : "idp_unavailable");
        }
        catch (BusinessErrorException)
        {
            return new SecurityAuditSourceStatus(
                SecurityAuditSources.Identity,
                false,
                SecurityAuditCoverage.Complete,
                365,
                "idp_unavailable");
        }
    }

    private static SecurityAuditEvent ToEvent(IdpAuditItem item)
        => new(
            item.Id,
            item.OccurredAt,
            SecurityAuditSources.Identity,
            item.Category,
            new SecurityAuditActor(
                item.Actor?.Type ?? "user",
                item.Actor?.Id,
                item.Actor?.Name),
            item.Action,
            new SecurityAuditTarget(
                item.Target?.Type,
                item.Target?.Id),
            item.Result,
            item.CorrelationId,
            string.IsNullOrWhiteSpace(item.Coverage)
                ? SecurityAuditCoverage.Complete
                : item.Coverage,
            item.Details);

    private static void Add(
        IDictionary<string, string?> parameters,
        string key,
        string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parameters[key] = value;
        }
    }

    private sealed record IdpAuditEnvelope(
        string Source,
        [property: JsonPropertyName("schema_version")] int SchemaVersion,
        IReadOnlyList<IdpAuditItem> Items,
        [property: JsonPropertyName("next_cursor")] string? NextCursor,
        [property: JsonPropertyName("has_more")] bool HasMore,
        string Coverage,
        [property: JsonPropertyName("retention_days")] int RetentionDays,
        IReadOnlyList<string> Warnings);

    private sealed record IdpAuditItem(
        string Id,
        [property: JsonPropertyName("occurred_at")] DateTimeOffset OccurredAt,
        string Source,
        string Category,
        IdpAuditActorInfo? Actor,
        string Action,
        IdpAuditTargetInfo? Target,
        string Result,
        [property: JsonPropertyName("correlation_id")] string? CorrelationId,
        string Coverage,
        JsonElement? Details);

    private sealed record IdpAuditActorInfo(
        string? Type,
        string? Id,
        string? Name);

    private sealed record IdpAuditTargetInfo(
        string? Type,
        string? Id);
}
