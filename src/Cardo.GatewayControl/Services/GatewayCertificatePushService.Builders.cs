using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayCertificatePushService
{
    private async Task<ConfigSnapshot?> LoadBaseSnapshotAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var targetId = await db.GatewayDeployments
            .Where(x => x.Id == deploymentId && x.DeletedAt == null)
            .Select(x => x.AppliedReleaseId)
            .FirstOrDefaultAsync(cancellationToken);

        if (targetId is null)
        {
            return null;
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == targetId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        return snapshotId is null
            ? null
            : await db.ConfigSnapshots
                .Include(x => x.Resources)
                .FirstOrDefaultAsync(x => x.Id == snapshotId, cancellationToken);
    }

    private static (JsonObject Body, IReadOnlyList<CompiledSecret> Secrets) BuildSsl(
        GatewayCertificateBinding binding,
        IReadOnlyList<CertificatePairMaterial> pairs)
    {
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
