using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

public static partial class GatewayObjectCompiler
{
    private static void CompileConsumers(CompileContext context)
    {
        foreach (var consumer in context.Input.Consumers.Where(x => x.Enabled))
        {
            var body = new JsonObject
            {
                ["username"] = consumer.Username,
                ["desc"] = consumer.DisplayName,
                ["plugins"] = new JsonObject(),
                ["labels"] = CompileJson.Labels(GatewayLabels.For(
                    SnapshotResourceKinds.Consumer,
                    consumer.DeploymentId,
                    consumer.Id,
                    consumer.EnvironmentId)),
            };

            if (consumer.ConsumerGroupId is { } groupId
                && context.Groups.TryGetValue(groupId, out var group)
                && group.Enabled)
            {
                body["group_id"] = groupId.ToString();
            }

            context.Add(
                SnapshotResourceKinds.Consumer,
                consumer.Username,
                body,
                [],
                consumer.ConsumerGroupId is { } dependencyGroup
                    ? [new ResourceDependency(SnapshotResourceKinds.ConsumerGroup, dependencyGroup.ToString())]
                    : []);

            foreach (var credential in context.CredentialsByConsumer.GetValueOrDefault(consumer.Id) ?? [])
            {
                if (!IsCredentialActive(context, credential))
                {
                    continue;
                }

                var secretMap = context.CredentialSecrets.GetValueOrDefault(credential.Id)
                                ?? new Dictionary<string, string>();
                var pluginConfig = ParseObject(credential.Config);
                var compiledSecrets = new List<CompiledSecret>();
                var prefix = $"plugins.{credential.Type}.";

                foreach (var (fieldPath, value) in secretMap)
                {
                    var relative = fieldPath.StartsWith(prefix, StringComparison.Ordinal)
                        ? fieldPath[prefix.Length..]
                        : fieldPath;

                    SecretPaths.Set(pluginConfig, relative, SecretMarker.For(value));
                    compiledSecrets.Add(new CompiledSecret(
                        SnapshotResourceKinds.Credential,
                        $"{consumer.Username}/{credential.Id}",
                        fieldPath,
                        value));
                }

                var resourceId = $"{consumer.Username}/{credential.Id}";
                var credentialBody = new JsonObject
                {
                    ["id"] = credential.Id.ToString(),
                    ["plugins"] = new JsonObject
                    {
                        [credential.Type] = pluginConfig,
                    },
                };

                context.Add(
                    SnapshotResourceKinds.Credential,
                    resourceId,
                    credentialBody,
                    compiledSecrets,
                    [new ResourceDependency(SnapshotResourceKinds.Consumer, consumer.Username)]);
            }
        }
    }

    private static JsonObject ParseObject(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private static void CompileGlobalPlugins(CompileContext context)
    {
        if (context.Input.GlobalPlugins is not { } global)
        {
            return;
        }

        var parsed = Models.RouteModelJson.ParsePlugins(global.Plugins);

        if (parsed.Count == 0)
        {
            return;
        }

        var secrets = new List<CompiledSecret>();

        try
        {
            var plugins = PluginCompiler.BuildSimplePlugins(
                context,
                PluginPositions.Global,
                "global",
                global.DeploymentId.ToString(),
                SnapshotResourceKinds.GlobalRule,
                global.Plugins,
                secrets);

            if (plugins.Count == 0)
            {
                return;
            }

            var body = new JsonObject
            {
                ["id"] = global.DeploymentId.ToString(),
                ["plugins"] = plugins,
            };

            context.Add(
                SnapshotResourceKinds.GlobalRule,
                global.DeploymentId.ToString(),
                body,
                secrets,
                []);
        }
        catch (Shared.Abstractions.BusinessErrorException ex)
        {
            context.Block(
                "invalid_global_plugin",
                $"全局插件配置无效：{ex.Message}",
                SnapshotResourceKinds.GlobalRule,
                global.DeploymentId.ToString());
        }
    }

    private static bool IsCredentialActive(CompileContext context, GatewayConsumerCredential credential)
        => credential.RevokedAt is null
           && (credential.ExpiresAt is null || credential.ExpiresAt > context.Input.Now);
}
