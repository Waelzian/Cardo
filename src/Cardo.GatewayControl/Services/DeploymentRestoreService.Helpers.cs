using System.Text.Json.Nodes;
using Cardo.GatewayControl.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>备份恢复的 JSON 读取、ID 映射容器与计划记录。</summary>
public sealed partial class DeploymentRestoreService
{
    private async Task<int> NextSortOrderAsync(CancellationToken cancellationToken)
        => (await db.GatewayDeployments
                .Where(x => x.DeletedAt == null)
                .MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0) + 10;

    private static List<JsonObject> Rows(JsonObject model, string key)
        => (model[key] as JsonArray ?? []).OfType<JsonObject>().ToList();

    private static HashSet<string> Ids(IEnumerable<JsonObject> rows)
        => rows.Select(x => Text(x, "id")).Where(x => x is not null).Cast<string>()
            .ToHashSet(StringComparer.Ordinal);

    private static string? Text(JsonObject? obj, string key)
    {
        var node = obj?[key];
        return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private static int? Int(JsonObject? obj, string key)
    {
        var node = obj?[key];
        return node is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
    }

    private static bool Bool(JsonObject? obj, string key, bool fallback = false)
    {
        var node = obj?[key];
        return node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : fallback;
    }

    private static bool? BoolOrNull(JsonObject? obj, string key)
    {
        var node = obj?[key];
        return node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;
    }

    private static DateTimeOffset? DateTime(JsonObject? obj, string key)
    {
        var node = obj?[key];
        return node is JsonValue value && value.TryGetValue<DateTimeOffset>(out var time) ? time : null;
    }

    private static List<string> Strings(JsonObject? obj, string key)
        => (obj?[key] as JsonArray ?? [])
            .Select(x => x is JsonValue value && value.TryGetValue<string>(out var text) ? text : null)
            .Where(x => x is not null)
            .Cast<string>()
            .ToList();

    private static List<int> Ints(JsonObject? obj, string key)
        => (obj?[key] as JsonArray ?? [])
            .Select(x => x is JsonValue value && value.TryGetValue<int>(out var number) ? (int?)number : null)
            .Where(x => x is not null)
            .Select(x => x!.Value)
            .ToList();

    private static string? Raw(JsonNode? node)
        => node is null ? null : node.ToJsonString();

    private static Guid ParseGuid(string? value)
        => Guid.TryParse(value, out var id) ? id : Guid.Empty;

    private sealed record RestorePlan(
        JsonObject Model,
        Guid SourceDeploymentId,
        string Checksum,
        string IdentityMode,
        bool UnsafePluginsEnabled,
        bool NativeResourcesEnabled,
        bool PluginInstallationsEnabled,
        RestoreCounts Counts,
        List<string> Conflicts,
        List<string> Warnings,
        HashSet<string> ExcludedCertificates,
        HashSet<string> ExistingKeyHashes);

    private sealed class RestoreIds(Guid deploymentId, Guid sourceDeploymentId)
    {
        public Guid DeploymentId { get; } = deploymentId;
        public Guid SourceDeploymentId { get; } = sourceDeploymentId;
        public HashSet<string> ExistingKeyHashes { get; } = new(StringComparer.Ordinal);
    }
}
