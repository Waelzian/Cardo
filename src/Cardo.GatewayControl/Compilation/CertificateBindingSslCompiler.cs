using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 证书绑定到 APISIX SSL 资源的唯一构建口径：编译、系统推送与状态回写共用。
/// labels 同时记录材料版本与绑定定义哈希，状态回写据此判断数据面是否仍与当前绑定一致。
/// </summary>
public static class CertificateBindingSslCompiler
{
    public const string MaterialVersionLabel = "cardo-material-version";
    public const string ConfigHashLabel = "cardo-binding-config-hash";

    public static string ConfigHash(GatewayCertificateBinding binding)
    {
        var snis = binding.Snis
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x, StringComparer.Ordinal);
        var protocols = binding.SslProtocols
            .OrderBy(x => x, StringComparer.Ordinal);
        var clientCaHash = string.IsNullOrWhiteSpace(binding.ClientCa)
            ? string.Empty
            : ResourceNormalizer.HashText(binding.ClientCa);

        var canonical = string.Join('\n',
            binding.CertificateId.ToString(),
            binding.Name,
            binding.Usage,
            string.Join(',', snis),
            string.Join(',', protocols),
            binding.ClientDepth.ToString(System.Globalization.CultureInfo.InvariantCulture),
            clientCaHash);

        return ResourceNormalizer.HashText(canonical);
    }

    public static (JsonObject Body, IReadOnlyList<CompiledSecret> Secrets) Build(
        GatewayCertificateBinding binding,
        IReadOnlyList<CertificatePairMaterial> pairs)
    {
        var first = pairs[0];
        var labels = GatewayLabels.For(
            SnapshotResourceKinds.Ssl,
            binding.DeploymentId,
            binding.Id,
            binding.EnvironmentId);
        labels[MaterialVersionLabel] = binding.MaterialVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);
        labels[ConfigHashLabel] = ConfigHash(binding);

        var body = new JsonObject
        {
            ["id"] = binding.Id.ToString(),
            ["type"] = binding.Usage,
            ["desc"] = binding.Name,
            ["status"] = 1,
            ["cert"] = first.Cert,
            ["labels"] = CompileJson.Labels(labels),
        };

        var secrets = new List<CompiledSecret>
        {
            new(SnapshotResourceKinds.Ssl, binding.Id.ToString(), "key", first.Key),
        };

        if (binding.Usage == CertificateUsages.Server)
        {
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

        return (body, secrets);
    }
}
