using System.Text;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared;

namespace Cardo.GatewayControl.Services;

/// <summary>为应用商店实例生成可直接粘贴的入网命令；token 只出现在本次响应。</summary>
public static class GatewayEnrollmentCommandBuilder
{
    public static string Build(
        GatewayInstanceResponse instance,
        AgentEnrollmentTokenResponse token)
    {
        var builder = new StringBuilder("cardo-agent enroll");
        builder.Append(" --panel ").Append(Quote(token.PanelUrl));
        builder.Append(" --token ").Append(Quote(token.Token));
        builder.Append(" --name ").Append(Quote(instance.Name));

        var runtime = string.IsNullOrWhiteSpace(instance.RuntimeProvider)
            ? GatewayRuntimeKinds.Docker
            : GatewayRuntimeManifest.NormalizeKind(instance.RuntimeProvider);

        builder.Append(" --runtime ").Append(Quote(runtime));

        if (!string.IsNullOrWhiteSpace(instance.RuntimeResourceRef))
        {
            builder.Append(" --container ").Append(Quote(instance.RuntimeResourceRef));
        }

        if (instance.StreamPortRangeStart is { } start)
        {
            var end = instance.StreamPortRangeEnd ?? start;
            builder.Append(" --stream-port-range ").Append(start).Append('-').Append(end);
        }

        if (!string.IsNullOrWhiteSpace(token.ServerCertificateSha256))
        {
            builder.Append(" --server-cert-sha256 ").Append(Quote(token.ServerCertificateSha256));
        }

        return builder.ToString();
    }

    private static string Quote(string value)
        => value.Any(char.IsWhiteSpace) || value.Contains('"')
            ? $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\""
            : value;
}
