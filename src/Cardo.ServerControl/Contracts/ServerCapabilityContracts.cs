namespace Cardo.ServerControl.Contracts;

/// <summary>单个能力的实际可用性与原因码，来自代理真实探测而非静态声明。</summary>
public sealed record ServerCapabilityEntry(
    string Name,
    int Version,
    bool Available,
    string ReasonCode,
    string ReasonDetail,
    string? FactsJson);

/// <summary>能力清单快照；revision 随内容变化递增，observed_at 为代理探测时间。</summary>
public sealed record ServerCapabilityManifest(
    int SchemaVersion,
    long Revision,
    DateTimeOffset ObservedAt,
    IReadOnlyList<ServerCapabilityEntry> Capabilities);

public static class ServerCapabilitySupport
{
    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions =
        new(System.Text.Json.JsonSerializerDefaults.Web);

    public static ServerCapabilityManifest? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<ServerCapabilityManifest>(json, JsonOptions);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
