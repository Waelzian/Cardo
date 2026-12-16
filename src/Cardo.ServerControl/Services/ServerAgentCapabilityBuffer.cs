using System.Collections.Concurrent;
using System.Text.Json;
using Cardo.ServerControl.Contracts;

namespace Cardo.ServerControl.Services;

/// <summary>代理能力清单的最新结构化快照；由会话/能力上报更新，随遥测状态批量落库。</summary>
public sealed class ServerAgentCapabilityBuffer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public sealed record Entry(string Json, DateTime ObservedAt, long Revision);

    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();

    public void Set(Guid serverId, ServerCapabilityManifest manifest)
    {
        var entry = new Entry(
            JsonSerializer.Serialize(manifest, JsonOptions),
            manifest.ObservedAt.UtcDateTime,
            manifest.Revision);
        _entries[serverId] = entry;
    }

    public bool TryGet(Guid serverId, out Entry entry)
        => _entries.TryGetValue(serverId, out entry!);

    public static string? Serialize(ServerCapabilityManifest? manifest)
        => manifest is null ? null : JsonSerializer.Serialize(manifest, JsonOptions);
}
