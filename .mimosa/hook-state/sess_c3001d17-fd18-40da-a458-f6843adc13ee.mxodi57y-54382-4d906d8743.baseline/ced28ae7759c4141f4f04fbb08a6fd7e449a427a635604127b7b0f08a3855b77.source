using System.Net.Sockets;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Stores;

namespace Cardo.GatewayControl.Services;

public sealed record PrecheckOutcome(
    bool Ok,
    IReadOnlyList<CompileIssue> Issues,
    IReadOnlyList<string> Warnings,
    string? Version,
    int PluginCount,
    bool AdminKeyValid,
    bool ViewerKeyValid);

/// <summary>
/// 发布前远程预检：连通性、两把 key、版本、插件装载与位置、stream 模式、L4 端口可达性
/// 与逐资源 schema 校验。任一失败即 blocked，不写任何资源。
/// </summary>
public sealed class ApisixPrecheckService(
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    IGatewayDataPlane apisix,
    Security.SecretScrubber scrubber)
{
    public async Task<PrecheckOutcome> CheckAsync(
        GatewayDeployment deployment,
        IReadOnlyList<CompiledResource> resources,
        CancellationToken cancellationToken)
    {
        var issues = new List<CompileIssue>();
        var warnings = new List<string>();
        var keys = await credentials.FindAsync(deployment.Id, cancellationToken);

        if (keys is null)
        {
            issues.Add(new CompileIssue("credential_missing", "该部署没有可用的 Admin/Viewer 凭据。"));
            return new PrecheckOutcome(false, issues, warnings, deployment.ApisixVersion, 0, false, false);
        }

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
        var probe = await apisix.ProbeAsync(connection, DataPlaneKey.Admin, cancellationToken);
        var adminOk = probe.Reachable;

        if (!probe.Reachable)
        {
            issues.Add(probe.ErrorKind switch
            {
                ApisixProbeErrorKind.Unauthorized => new CompileIssue(
                    "admin_unauthorized",
                    "Admin key 被 Admin API 拒绝（401/403）。"),
                ApisixProbeErrorKind.Timeout => new CompileIssue(
                    "admin_timeout",
                    "Admin API 探测超时。"),
                _ => new CompileIssue(
                    "admin_unreachable",
                    probe.StatusCode is null
                        ? $"无法连接 Admin API：{probe.Error}"
                        : $"Admin API 返回 {probe.StatusCode}。"),
            });
        }

        var viewer = await apisix.ValidateKeyAsync(connection, DataPlaneKey.Viewer, cancellationToken);
        var viewerOk = viewer.Ok;

        if (adminOk && !viewerOk)
        {
            issues.Add(new CompileIssue("viewer_unauthorized", "Viewer key 无法读取 Admin API。"));
        }

        var pluginCount = 0;
        var httpPlugins = new HashSet<string>(StringComparer.Ordinal);
        var streamPlugins = new HashSet<string>(StringComparer.Ordinal);
        var httpPluginListLoaded = false;
        var streamPluginListLoaded = false;

        if (viewerOk)
        {
            try
            {
                var plugins = await apisix.ListPluginsAsync(connection, cancellationToken);
                pluginCount = plugins.Count;
                httpPlugins = plugins.ToHashSet(StringComparer.Ordinal);
                httpPluginListLoaded = true;
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                issues.Add(new CompileIssue("plugin_list_failed", "读取 APISIX 插件清单失败。"));
            }

            try
            {
                var plugins = await apisix.ListPluginsAsync(connection, cancellationToken, "stream");
                streamPlugins = plugins.ToHashSet(StringComparer.Ordinal);
                streamPluginListLoaded = true;
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                // 部分部署不暴露 stream 子系统；L4 资源存在时再阻断。
            }
        }

        if (probe.Version is { } version)
        {
            if (!IsAtLeast(version, 3, 17))
            {
                issues.Add(new CompileIssue("apisix_version_unsupported", $"APISIX 版本 {version} 低于 3.17，不能发布。"));
            }
            else if (!version.StartsWith("3.21.", StringComparison.Ordinal))
            {
                warnings.Add($"APISIX 版本 {version} 不是本版验证过的 3.21.x。");
            }
        }

        CheckPluginAvailability(resources, httpPlugins, streamPlugins, issues);

        var streamRoutes = resources
            .Where(x => x.Kind == SnapshotResourceKinds.StreamRoute)
            .ToList();

        if (viewerOk
            && httpPluginListLoaded
            && httpPlugins.Count == 0
            && resources.Any(HasPlugins))
        {
            issues.Add(new CompileIssue(
                "plugin_catalog_empty",
                "APISIX 返回了空插件清单；为避免误判，发布已阻断。请检查 Admin API 或重新探测。"));
        }

        if (viewerOk && streamRoutes.Count > 0 && !streamPluginListLoaded)
        {
            issues.Add(new CompileIssue(
                "plugin_list_failed",
                "该部署有 L4 路由，但读取 stream 插件清单失败；无法确认 stream 插件已装载。"));
        }

        if (streamRoutes.Count > 0)
        {
            await CheckStreamAsync(deployment, connection, streamRoutes, warnings, issues, cancellationToken);
        }

        if (adminOk)
        {
            // APISIX 3.21 的 schema/validate/plugin_metadata 返回 500；元数据由保存期
            // metadata_schema 校验，发布时以 PUT 的返回为准。
            foreach (var resource in resources.Where(x => x.Kind is not (
                         SnapshotResourceKinds.Credential or SnapshotResourceKinds.PluginMetadata)))
            {
                var result = await apisix.ValidateSchemaAsync(
                    connection,
                    resource.Kind,
                    resource.RuntimeBody(),
                    cancellationToken);

                if (!result.Ok)
                {
                    issues.Add(new CompileIssue(
                        "schema_invalid",
                        scrubber.ScrubAndTruncate(
                            $"{resource.Kind} {resource.ResourceId} schema 校验失败：{result.Error}",
                            resource.Secrets) ?? "schema 校验失败。",
                        resource.Kind,
                        resource.ResourceId));
                }
            }
        }

        return new PrecheckOutcome(
            issues.Count == 0,
            issues,
            warnings,
            probe.Version ?? deployment.ApisixVersion,
            pluginCount,
            adminOk,
            viewerOk);
    }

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
