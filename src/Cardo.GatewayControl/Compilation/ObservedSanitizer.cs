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
        IReadOnlyDictionary<string, JsonObject> pluginSchemas,
        IReadOnlyList<string>? secretPaths = null)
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

        // 原生资源的密钥路径由用户标注；APISIX 读回的是明文，入库前替换为通用占位符。
        // 凭据的 key 走下面的指纹逻辑，先替换会破坏指纹比对。
        if (kind != SnapshotResourceKinds.Credential)
        {
            foreach (var path in secretPaths ?? [])
            {
                SecretPaths.Set(clone, path, SecretMarker.Generic);
            }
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

                var schema = pluginSchemas.GetValueOrDefault(pair.Key);

                // 既非类型化又无 schema：不知道哪些字段是密钥，整体脱敏而不是把明文写进观测。
                // 身份覆盖插件没有探测 schema，但有静态密钥字段表，按密钥脱敏后仍可比较。
                if (schema is null
                    && PluginCatalog.Find(pair.Key) is null
                    && !PluginSupport.IsSystemGenerated(pair.Key)
                    && !PluginSupport.IsIdentityCovered(pair.Key))
                {
                    plugins[pair.Key] = new JsonObject { ["_cardo_redacted"] = true };
                    continue;
                }

                foreach (var field in PluginSupport.EncryptFields(pair.Key, schema))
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
