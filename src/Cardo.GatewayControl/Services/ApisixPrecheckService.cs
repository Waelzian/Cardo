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
/// 发布前远程预检：连通性、两把 key、版本、插件清单与逐资源 schema 校验。
/// 任一失败即 blocked，不写任何资源。
/// </summary>
public sealed class ApisixPrecheckService(
    DeploymentCredentialStore credentials,
    ApisixAdminClient apisix)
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

        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
        var probe = await apisix.ProbeAsync(connection, cancellationToken);
        var adminOk = probe.Reachable;

        if (!probe.Reachable)
        {
            issues.Add(new CompileIssue(
                "admin_unreachable",
                probe.StatusCode is null
                    ? $"无法连接 Admin API：{probe.Error}"
                    : $"Admin API 返回 {probe.StatusCode}。"));
        }

        var viewer = await apisix.ProbeViewerAsync(connection, cancellationToken);
        var viewerOk = viewer.Ok;

        if (adminOk && !viewerOk)
        {
            issues.Add(new CompileIssue("viewer_unauthorized", "Viewer key 无法读取 Admin API。"));
        }

        var pluginCount = 0;
        var availablePlugins = new HashSet<string>(StringComparer.Ordinal);

        if (viewerOk)
        {
            try
            {
                var plugins = await apisix.ListPluginsAsync(connection, cancellationToken);
                pluginCount = plugins.Count;
                availablePlugins = plugins.ToHashSet(StringComparer.Ordinal);
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                issues.Add(new CompileIssue("plugin_list_failed", "读取 APISIX 插件清单失败。"));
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

        var usedPlugins = UsedPlugins(resources);
        if (availablePlugins.Count > 0)
        {
            foreach (var plugin in usedPlugins.Where(x => !availablePlugins.Contains(x)))
            {
                issues.Add(new CompileIssue("plugin_not_enabled", $"APISIX 未启用插件 {plugin}。"));
            }
        }

        if (adminOk)
        {
            foreach (var resource in resources)
            {
                var result = await apisix.ValidateSchemaAsync(
                    connection,
                    resource.Kind,
                    resource.Body,
                    cancellationToken);

                if (!result.Ok)
                {
                    issues.Add(new CompileIssue(
                        "schema_invalid",
                        $"{resource.Kind} {resource.ResourceId} schema 校验失败：{result.Error}",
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

    private static HashSet<string> UsedPlugins(IReadOnlyList<CompiledResource> resources)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);

        foreach (var resource in resources.Where(x => x.Kind == "route"))
        {
            if (resource.Body["plugins"] is JsonObject plugins)
            {
                foreach (var pair in plugins)
                {
                    result.Add(pair.Key);
                }
            }
        }

        return result;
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
