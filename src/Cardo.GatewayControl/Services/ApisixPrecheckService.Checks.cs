using System.Net.Sockets;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Stores;

namespace Cardo.GatewayControl.Services;

public sealed partial class ApisixPrecheckService
{
    private static void CheckPluginAvailability(
        IReadOnlyList<CompiledResource> resources,
        IReadOnlySet<string> httpPlugins,
        IReadOnlySet<string> streamPlugins,
        List<CompileIssue> issues)
    {
        foreach (var resource in resources)
        {
            if (resource.Kind == SnapshotResourceKinds.PluginMetadata)
            {
                if (httpPlugins.Count > 0 && !httpPlugins.Contains(resource.ResourceId))
                {
                    issues.Add(new CompileIssue(
                        "plugin_not_enabled",
                        $"插件 {resource.ResourceId} 的元数据来自更早的快照，但该插件当前未装载。",
                        resource.Kind,
                        resource.ResourceId));
                }

                continue;
            }

            if (resource.Body["plugins"] is not JsonObject plugins)
            {
                continue;
            }

            var available = resource.Kind == SnapshotResourceKinds.StreamRoute
                ? streamPlugins
                : httpPlugins;

            foreach (var plugin in plugins.Select(x => x.Key))
            {
                if (available.Count > 0 && !available.Contains(plugin))
                {
                    issues.Add(new CompileIssue(
                        "plugin_not_enabled",
                        $"{resource.Kind} {resource.ResourceId} 使用了 APISIX 未装载的插件 {plugin}。",
                        resource.Kind,
                        resource.ResourceId));
                }
            }
        }
    }

    private async Task CheckStreamAsync(
        GatewayDeployment deployment,
        ApisixConnection connection,
        IReadOnlyList<CompiledResource> streamRoutes,
        List<string> warnings,
        List<CompileIssue> issues,
        CancellationToken cancellationToken)
    {
        try
        {
            await apisix.ListResourcesAsync(
                connection,
                ApisixResourceKinds.StreamRoute,
                cancellationToken);
        }
        catch (ApisixException ex) when (ex.StatusCode == 400)
        {
            issues.Add(new CompileIssue(
                "stream_mode_disabled",
                "该部署未启用 APISIX stream 模式，不能发布 L4 路由。"));
            return;
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            issues.Add(new CompileIssue("stream_probe_failed", "读取 stream_routes 失败。"));
            return;
        }

        var host = ParseHost(deployment.DataPlaneUrl);

        if (host is null)
        {
            warnings.Add("部署未配置数据面地址，已跳过 L4 监听端口可达性探测。");
            return;
        }

        foreach (var port in streamRoutes
                     .Select(x => x.Body["server_port"]?.GetValue<int>())
                     .Where(x => x is not null)
                     .Select(x => x!.Value)
                     .Distinct())
        {
            if (!await CanConnectAsync(host, port, cancellationToken))
            {
                warnings.Add($"数据面 {host}:{port} 当前不可达，请确认 stream_proxy.listen 已包含该端口。");
            }
        }
    }

    private static bool HasPlugins(CompiledResource resource)
        => resource.Kind == SnapshotResourceKinds.PluginMetadata
           || resource.Body["plugins"] is JsonObject { Count: > 0 };

    private static string? ParseHost(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        return uri.Host;
    }

    private static async Task<bool> CanConnectAsync(
        string host,
        int port,
        CancellationToken cancellationToken)
    {
        try
        {
            using var client = new TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(1500));
            await client.ConnectAsync(host, port, timeout.Token);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    private static bool IsAtLeast(string version, int major, int minor)
    {
        var parts = version.Split('.');
        return parts.Length >= 2
               && int.TryParse(parts[0], out var majorValue)
               && int.TryParse(parts[1], out var minorValue)
               && (majorValue > major || (majorValue == major && minorValue >= minor));
    }
}
