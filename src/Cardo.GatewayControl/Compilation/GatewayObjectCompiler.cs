using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>证书、消费者、消费者组、凭据、全局规则与插件元数据的编译。</summary>
public static partial class GatewayObjectCompiler
{
    public static void CompileAll(CompileContext context)
    {
        PluginMetadataCompiler.Build(context);
        CompileCertificates(context);
        CompileConsumerGroups(context);
        CompileConsumers(context);
        CompileGlobalPlugins(context);
    }

    private static void CompileCertificates(CompileContext context)
    {
        foreach (var binding in context.Input.CertificateBindings)
        {
            var pairs = context.CertificateMaterials.GetValueOrDefault(binding.Id) ?? [];
            var certificate = context.Certificates.GetValueOrDefault(binding.CertificateId);

            if (pairs.Count == 0)
            {
                if (certificate?.Source == CertificateSources.Acme)
                {
                    context.Warn($"ACME 证书 {binding.Name} 尚未签发，未生成运行时证书。");
                    continue;
                }

                context.Block(
                    "certificate_without_material",
                    $"证书绑定 {binding.Name} 没有可用的证书与私钥。",
                    SnapshotResourceKinds.Ssl,
                    binding.Id.ToString(),
                    binding.Name);
                continue;
            }

            var secrets = new List<CompiledSecret>();
            var first = pairs[0];
            var labels = GatewayLabels.For(
                SnapshotResourceKinds.Ssl,
                binding.DeploymentId,
                binding.Id);
            labels["cardo-material-version"] = binding.MaterialVersion.ToString();

            var body = new JsonObject
            {
                ["id"] = binding.Id.ToString(),
                ["type"] = binding.Usage,
                ["desc"] = binding.Name,
                ["status"] = 1,
                ["cert"] = first.Cert,
                ["labels"] = CompileJson.Labels(labels),
            };

            secrets.Add(new CompiledSecret(
                SnapshotResourceKinds.Ssl,
                binding.Id.ToString(),
                "key",
                first.Key));

            if (binding.Usage == CertificateUsages.Server)
            {
                if (binding.Snis.Count == 0)
                {
                    context.Block(
                        "certificate_without_sni",
                        $"server 证书绑定 {binding.Name} 至少需要一个 SNI。",
                        SnapshotResourceKinds.Ssl,
                        binding.Id.ToString(),
                        binding.Name);
                    continue;
                }

                body["snis"] = CompileJson.Strings(binding.Snis);

                if (binding.SslProtocols.Count > 0)
                {
                    body["ssl_protocols"] = CompileJson.Strings(binding.SslProtocols);
                }

                if (!string.IsNullOrWhiteSpace(binding.ClientCa))
                {
                    body["client"] = new JsonObject
                    {
                        ["ca"] = binding.ClientCa,
                        ["depth"] = binding.ClientDepth,
                    };
                }
            }

            if (pairs.Count > 1)
            {
                var certs = new JsonArray();

                for (var i = 1; i < pairs.Count; i++)
                {
                    certs.Add(pairs[i].Cert);
                    secrets.Add(new CompiledSecret(
                        SnapshotResourceKinds.Ssl,
                        binding.Id.ToString(),
                        $"keys[{i - 1}]",
                        pairs[i].Key));
                }

                body["certs"] = certs;
            }

            context.Add(SnapshotResourceKinds.Ssl, binding.Id.ToString(), body, secrets, []);
        }
    }

    private static void CompileConsumerGroups(CompileContext context)
    {
        foreach (var group in context.Input.ConsumerGroups.Where(x => x.Enabled))
        {
            var secrets = new List<CompiledSecret>();

            try
            {
                var plugins = PluginCompiler.BuildSimplePlugins(
                    context,
                    PluginPositions.ConsumerGroup,
                    "consumer_group",
                    group.Id.ToString(),
                    SnapshotResourceKinds.ConsumerGroup,
                    group.Plugins,
                    secrets);

                var body = new JsonObject
                {
                    ["id"] = group.Id.ToString(),
                    ["name"] = group.Name,
                    ["plugins"] = plugins,
                    ["labels"] = CompileJson.Labels(GatewayLabels.For(
                        SnapshotResourceKinds.ConsumerGroup,
                        group.DeploymentId,
                        group.Id)),
                };

                if (group.Description is { Length: > 0 })
                {
                    body["desc"] = group.Description.Length <= 256
                        ? group.Description
                        : group.Description[..256];
                }

                context.Add(
                    SnapshotResourceKinds.ConsumerGroup,
                    group.Id.ToString(),
                    body,
                    secrets,
                    []);
            }
            catch (Shared.Abstractions.BusinessErrorException ex)
            {
                context.Block(
                    "invalid_consumer_group_plugin",
                    $"消费者组 {group.Name} 的插件配置无效：{ex.Message}",
                    SnapshotResourceKinds.ConsumerGroup,
                    group.Id.ToString(),
                    group.Name);
            }
        }
    }
}
