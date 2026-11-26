using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 读回资源入库前脱敏：SSL 私钥移除，凭据与插件 encrypt_fields 替换为指纹占位符。
/// 观测、漂移与发布步骤都只保存脱敏体。
/// </summary>
public static class ObservedSanitizer
{
    public static JsonNode Sanitize(
        string kind,
        JsonNode body,
        IReadOnlyDictionary<string, JsonObject> pluginSchemas)
    {
        var clone = (JsonObject)body.DeepClone();
        clone.Remove("create_time");
        clone.Remove("update_time");

        if (kind == SnapshotResourceKinds.Ssl)
        {
            clone.Remove("key");
            clone.Remove("keys");
            return clone;
        }

        if (kind == SnapshotResourceKinds.PluginMetadata)
        {
            // APISIX 在 value 里补写 id；草稿不存 id，比较前剔除。
            clone.Remove("id");
            clone.Remove("_meta");
            return clone;
        }

        if (kind == SnapshotResourceKinds.Credential
            && clone["plugins"] is JsonObject credentialPlugins
            && credentialPlugins["key-auth"] is JsonObject keyAuth)
        {
            var credentialKey = SecretPaths.Read(keyAuth, "key");

            if (!string.IsNullOrEmpty(credentialKey))
            {
                SecretPaths.Set(keyAuth, "key", SecretMarker.For(credentialKey));
            }
        }

        if (clone["plugins"] is JsonObject plugins)
        {
            foreach (var pair in plugins.ToList())
            {
                if (pair.Value is not JsonObject instance)
                {
                    continue;
                }

                foreach (var field in PluginSupport.EncryptFields(
                             pair.Key,
                             pluginSchemas.GetValueOrDefault(pair.Key)))
                {
                    var value = SecretPaths.Read(instance, field);

                    if (!string.IsNullOrEmpty(value))
                    {
                        SecretPaths.Set(
                            instance,
                            field,
                            kind == SnapshotResourceKinds.Credential
                                ? SecretMarker.For(value)
                                : SecretMarker.Generic);
                    }
                }
            }
        }

        return clone;
    }
}
