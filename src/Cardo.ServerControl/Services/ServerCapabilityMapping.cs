using Cardo.ServerControl.Contracts;

namespace Cardo.ServerControl.Services;

/// <summary>能力清单派生：有结构化清单时以其“可用”条目为准，避免旧遥测能力列表长期陈旧。</summary>
internal static class ServerCapabilityMapping
{
    public static IReadOnlyList<string> Available(string? legacyCapabilities, string? manifestJson)
    {
        var manifest = ServerCapabilitySupport.Parse(manifestJson);
        if (manifest is not null)
        {
            return manifest.Capabilities
                .Where(x => x.Available)
                .Select(x => x.Name)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return ServerCommandSupport.ReadList(legacyCapabilities);
    }

    public static string SerializeAvailable(string? manifestJson, IEnumerable<string> fallback)
    {
        var manifest = ServerCapabilitySupport.Parse(manifestJson);
        IEnumerable<string> values = manifest is not null
            ? manifest.Capabilities
                .Where(x => x.Available)
                .Select(x => x.Name)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(64)
            : fallback;

        return System.Text.Json.JsonSerializer.Serialize(values.ToList());
    }
}
