using System.Text.Json.Nodes;
using Cardo.GatewayControl.Compilation;

namespace Cardo.GatewayControl.Services;

public sealed partial class DeploymentBackupService
{
    public static string ComputeChecksum(JsonObject document)
    {
        var clone = (JsonObject)document.DeepClone();
        clone.Remove("checksum");
        return "sha256:" + ResourceNormalizer.HashText(ResourceNormalizer.Serialize(clone));
    }

    private static JsonArray Array<T>(IEnumerable<T> source, Func<T, JsonObject> map)
        => new(source.Select(x => (JsonNode)map(x)).ToArray());

    private static JsonArray StringArray(IEnumerable<string> values)
        => new(values.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());

    private static JsonArray IntArray(IEnumerable<int> values)
        => new(values.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());

    /// <summary>把数据库里的 JSON 字符串嵌入为 JSON 值；损坏时退化为字符串，避免导出失败。</summary>
    private static JsonNode? Json(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(raw);
        }
        catch (System.Text.Json.JsonException)
        {
            return JsonValue.Create(raw);
        }
    }
}
