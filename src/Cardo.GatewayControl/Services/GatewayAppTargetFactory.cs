using System.Globalization;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>把网关应用运行态快照映射为登记目标；只做内存计算，不访问数据库。</summary>
internal static class GatewayAppTargetFactory
{
    /// <summary>应用清单中用于四层监听的端口名。</summary>
    public const string StreamPortName = "stream";

    /// <summary>Prometheus 导出路径；APISIX 默认指标端点。</summary>
    public const string MetricsPath = "/apisix/prometheus/metrics";

    public static GatewayAppTarget? TryBuild(AppGatewayRuntime runtime, ILogger logger)
    {
        var adminPort = FindPort(runtime, runtime.Gateway.AdminPortName);
        var dataPort = FindPort(runtime, runtime.Gateway.DataPlanePortName);

        if (adminPort is null || dataPort is null)
        {
            logger.LogWarning(
                "应用部署 {DeploymentId} 缺少 admin/data 端口映射（{AdminPort}/{DataPort}），跳过网关登记。",
                runtime.AppDeploymentId,
                runtime.Gateway.AdminPortName,
                runtime.Gateway.DataPlanePortName);
            return null;
        }

        var hasAdminKey = TryReadSecret(runtime, runtime.Gateway.AdminKeyParameter, out var adminKey);
        var hasViewerKey = TryReadSecret(runtime, runtime.Gateway.ViewerKeyParameter, out var viewerKey);

        if (!hasAdminKey || !hasViewerKey)
        {
            logger.LogWarning(
                "应用部署 {DeploymentId} 缺少 admin/viewer 密钥参数（{AdminKey}/{ViewerKey}），跳过网关登记。",
                runtime.AppDeploymentId,
                runtime.Gateway.AdminKeyParameter,
                runtime.Gateway.ViewerKeyParameter);
            return null;
        }

        var host = FormatHost(runtime.NodeAddress);
        if (host is null)
        {
            logger.LogWarning("应用部署 {DeploymentId} 的节点地址不可用，跳过网关登记。", runtime.AppDeploymentId);
            return null;
        }

        var adminUrl = $"http://{host}:{adminPort.HostPort}";
        if (!Uri.TryCreate(adminUrl, UriKind.Absolute, out _))
        {
            logger.LogWarning(
                "应用部署 {DeploymentId} 生成的 Admin URL 无效：{AdminUrl}。",
                runtime.AppDeploymentId,
                adminUrl);
            return null;
        }

        var metricsPort = FindPort(runtime, runtime.Gateway.MetricsPortName);
        var metricsUrl = metricsPort is null
            ? null
            : $"http://{host}:{metricsPort.HostPort}{MetricsPath}";
        var streamPort = FindPort(runtime, StreamPortName);

        var (longitude, latitude) = ReadCoordinates(
            runtime.Config,
            runtime.Gateway.LongitudeParameter,
            runtime.Gateway.LatitudeParameter);
        var regionLabel = Truncate(
            ReadConfigValue(runtime.Config, runtime.Gateway.RegionLabelParameter) ?? string.Empty,
            100);

        var resourceName = string.IsNullOrWhiteSpace(runtime.Gateway.RuntimeResourceName)
            ? "apisix"
            : runtime.Gateway.RuntimeResourceName.Trim();
        var shortId = runtime.AppDeploymentId.ToString("N")[..12];
        var agentMode = string.IsNullOrWhiteSpace(runtime.Gateway.AgentMode)
            ? GatewayAgentModes.None
            : runtime.Gateway.AgentMode;

        if (agentMode == GatewayAgentModes.Sidecar)
        {
            // sidecar 自动入网尚未实现；先按 external 暴露一键命令，避免形成无解状态。
            logger.LogWarning(
                "应用部署 {DeploymentId} 声明 agent.mode=sidecar，本期按 external 处理。",
                runtime.AppDeploymentId);
            agentMode = GatewayAgentModes.External;
        }

        return new GatewayAppTarget(
            adminUrl,
            metricsUrl,
            $"http://{host}:{dataPort.HostPort}",
            regionLabel.Length > 0 ? regionLabel : null,
            longitude,
            latitude,
            adminKey,
            viewerKey,
            $"cardo-app-{shortId}-{resourceName}",
            string.IsNullOrWhiteSpace(runtime.Gateway.RuntimeKind)
                ? GatewayRuntimeKinds.Docker
                : runtime.Gateway.RuntimeKind,
            agentMode,
            streamPort?.ContainerPort,
            streamPort?.ContainerPort);
    }

    internal static string Truncate(string value, int max)
        => value.Length <= max
            ? value
            : value[..(char.IsHighSurrogate(value[max - 1]) ? max - 1 : max)];

    private static AppGatewayPort? FindPort(AppGatewayRuntime runtime, string? portName)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            return null;
        }

        return runtime.Ports.FirstOrDefault(
                   x => x.HostPort > 0 && string.Equals(x.PortName, portName, StringComparison.Ordinal))
               ?? runtime.Ports.FirstOrDefault(
                   x => x.HostPort > 0 && string.Equals(x.PortName, portName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryReadSecret(AppGatewayRuntime runtime, string? key, out string value)
    {
        value = string.Empty;

        if (string.IsNullOrWhiteSpace(key) || !runtime.Secrets.TryGetValue(key, out var raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length is 0 or > 256 || trimmed.Any(char.IsControl))
        {
            return false;
        }

        value = trimmed;
        return true;
    }

    private static string? ReadConfigValue(IReadOnlyDictionary<string, string> config, string? key)
        => !string.IsNullOrWhiteSpace(key)
           && config.TryGetValue(key, out var value)
           && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;

    private static (double? Longitude, double? Latitude) ReadCoordinates(
        IReadOnlyDictionary<string, string> config,
        string? longitudeParameter,
        string? latitudeParameter)
    {
        var longitudeText = ReadConfigValue(config, longitudeParameter);
        var latitudeText = ReadConfigValue(config, latitudeParameter);

        if (longitudeText is null || latitudeText is null
            || !double.TryParse(longitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
            || !double.TryParse(latitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude)
            || longitude is < -180 or > 180
            || latitude is < -90 or > 90)
        {
            return (null, null);
        }

        return (longitude, latitude);
    }

    /// <summary>把节点地址格式化为 URL host；IPv6 需要方括号。</summary>
    private static string? FormatHost(string address)
    {
        var text = address.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        if (text.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
            {
                return null;
            }

            text = uri.Host;
        }

        if (text.Length == 0)
        {
            return null;
        }

        return text.Contains(':') && !text.StartsWith('[') ? $"[{text}]" : text;
    }
}

internal sealed record GatewayAppTarget(
    string AdminUrl,
    string? MetricsUrl,
    string? DataPlaneUrl,
    string? RegionLabel,
    double? Longitude,
    double? Latitude,
    string AdminKey,
    string ViewerKey,
    string RuntimeResourceRef,
    string RuntimeKind,
    string AgentMode,
    int? StreamPortRangeStart,
    int? StreamPortRangeEnd);
