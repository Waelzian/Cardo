using System.Text.Json;
using Mc609.Gateway.Configuration;

namespace Mc609.Management.Infrastructure;

/// <summary>
/// 契约同时提供表单友好的 metadata 与 YARP 形态的 yarp 对象。
/// 阶段 4 的 yarp 只允许 metadata；出现 transforms 等键直接拒绝。
/// </summary>
public static class GatewayYarpRequestResolver
{
    public static Dictionary<string, string> Resolve(
        IReadOnlyDictionary<string, string>? metadata,
        JsonElement? yarp,
        string entityName)
    {
        if (yarp is not { } value)
        {
            return metadata is null
                ? new Dictionary<string, string>()
                : new Dictionary<string, string>(metadata);
        }

        var parsed = GatewayYarpExtensionParser.ParseMetadataOnly(
            value.GetRawText(),
            entityName);

        return new Dictionary<string, string>(parsed);
    }
}
