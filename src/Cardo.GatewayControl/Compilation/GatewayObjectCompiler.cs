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

            if (!context.Input.CertificatePushEnabled
                && certificate?.Source == CertificateSources.Acme)
            {
                context.Block(
                    "certificate_push_disabled",
                    $"网关未开启证书推送，ACME 证书绑定 {binding.Name} 不能进入发布；请删除绑定或开启证书推送。",
                    SnapshotResourceKinds.Ssl,
                    binding.Id.ToString(),
                    binding.Name);
                continue;
            }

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

            if (binding.Usage == CertificateUsages.Server && binding.Snis.Count == 0)
            {
                context.Block(
                    "certificate_without_sni",
                    $"server 证书绑定 {binding.Name} 至少需要一个 SNI。",
                    SnapshotResourceKinds.Ssl,
                    binding.Id.ToString(),
                    binding.Name);
                continue;
            }

            var (body, secrets) = CertificateBindingSslCompiler.Build(binding, pairs);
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
                        group.Id,
                        group.EnvironmentId)),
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
