using Cardo.ControlPanel.Contracts;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.ControlPanel.Services;

/// <summary>一键暴露的请求校验与 APISIX 资源构造；不访问数据库。</summary>
public static class GatewayExposeRules
{
    private static readonly string[] NetworkModes = ["same-host", "lan", "tunnel", "public", "custom"];

    public static void Validate(ExposeToGatewayRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ApplicationName)
            || request.ApplicationName.Trim().Length > 100)
        {
            throw BusinessErrorException.InvalidField(
                "application_name_invalid",
                "applicationName",
                "应用名必须为 1 到 100 个字符。");
        }

        if (!NetworkModes.Contains(request.NetworkMode))
        {
            throw BusinessErrorException.InvalidField(
                "network_mode_invalid",
                "networkMode",
                "网络模式只能是 same-host / lan / tunnel / public / custom。");
        }

        if (request.NetworkMode == "custom" && string.IsNullOrWhiteSpace(request.UpstreamHost))
        {
            throw BusinessErrorException.InvalidField(
                "upstream_host_required",
                "upstreamHost",
                "自定义网络模式必须填写上游主机。");
        }

        if (request.TargetPort is < 1 or > 65535)
        {
            throw BusinessErrorException.InvalidField(
                "target_port_invalid",
                "targetPort",
                "目标端口必须在 1-65535。");
        }

        if (request.Protocol is not ("http" or "tcp" or "udp"))
        {
            throw BusinessErrorException.InvalidField(
                "protocol_invalid",
                "protocol",
                "协议只能是 http / tcp / udp。");
        }

        if (request.Protocol is "tcp" or "udp" && request.ListenPort is not (>= 1 and <= 65535))
        {
            throw BusinessErrorException.InvalidField(
                "listen_port_required",
                "listenPort",
                "L4 暴露必须指定网关监听端口。");
        }

        if (request.AuthMode is not ("public" or "login" or "role" or "api_key"))
        {
            throw BusinessErrorException.InvalidField(
                "auth_mode_invalid",
                "authMode",
                "保护模式只能是 public / login / role / api_key。");
        }
    }

    public static ClusterUpsertRequest BuildCluster(ExposeToGatewayRequest request, string upstreamHost)
        => new(
            $"expose-{Slug(request.ApplicationName)}-{request.TargetPort}",
            $"一键暴露：{upstreamHost}:{request.TargetPort}",
            "http",
            "roundrobin",
            null,
            null,
            "node",
            null,
            6m,
            60m,
            60m,
            1,
            null,
            false,
            null,
            null,
            10,
            3,
            2,
            3,
            false,
            null,
            null,
            2,
            3,
            3,
            3,
            320,
            60m,
            1000,
            false,
            0,
            0,
            null,
            null,
            null);

    public static RouteUpsertRequest BuildRoute(
        ExposeToGatewayRequest request,
        Guid applicationId,
        Guid clusterId)
    {
        var stream = request.Protocol is "tcp" or "udp";
        var protection = request.AuthMode switch
        {
            "public" => RouteProtections.Anonymous,
            "api_key" => RouteProtections.ApiKey,
            _ => RouteProtections.Bearer,
        };

        var scopes = string.IsNullOrWhiteSpace(request.RoleScopes)
            ? null
            : request.RoleScopes.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

        IReadOnlyDictionary<string, IReadOnlyList<string>>? methodScopes = null;
        if (scopes is { Count: > 0 })
        {
            var methods = stream
                ? new[] { "TCP" }
                : ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];
            methodScopes = methods.ToDictionary(x => x, _ => (IReadOnlyList<string>)scopes);
        }

        var hosts = string.IsNullOrWhiteSpace(request.Domain)
            ? []
            : new List<string> { request.Domain.Trim().ToLowerInvariant() };

        return new RouteUpsertRequest(
            stream ? RouteKinds.Stream : RouteKinds.Http,
            applicationId,
            $"expose-{Slug(request.ApplicationName)}-{request.TargetPort}",
            $"一键暴露 {request.SourceType ?? "node"}:{request.SourceId ?? "-"}",
            hosts,
            stream ? [] : [new RoutePathRequest(NormalizePath(request.PathPrefix), RoutePathTypes.Prefix)],
            [],
            [],
            [],
            methodScopes,
            10,
            false,
            stream ? RouteProtections.Anonymous : protection,
            stream ? null : clusterId,
            stream
                ? new TrafficSplitRequest([new TrafficSplitRuleRequest(null, [new TrafficSplitTargetRequest(clusterId, 100)])])
                : null,
            protection == RouteProtections.ApiKey && request.ConsumerGroupId is { } groupId && !stream
                ? new ConsumerBindingRequest("group", null, groupId)
                : null,
            null,
            stream ? request.ListenPort : null,
            null,
            null,
            [],
            false,
            stream ? null : new System.Text.Json.Nodes.JsonObject(),
            null,
            true);
    }

    public static string BuildAccessUrl(ExposeToGatewayRequest request)
    {
        var host = string.IsNullOrWhiteSpace(request.Domain)
            ? (request.UpstreamHost ?? "127.0.0.1")
            : request.Domain.Trim();

        return request.Protocol is "tcp" or "udp"
            ? $"{request.Protocol}://{host}:{request.ListenPort}"
            : $"http://{host}{NormalizePath(request.PathPrefix)}";
    }

    public static string NormalizePath(string? path)
    {
        var value = (path ?? "/").Trim();
        if (value.Length == 0)
        {
            return "/";
        }
        return value.StartsWith('/') ? value : "/" + value;
    }

    private static string Slug(string value)
    {
        var chars = value.Trim().ToLowerInvariant()
            .Select(x => char.IsAsciiLetterOrDigit(x) ? x : '-')
            .ToArray();
        var slug = new string(chars).Trim('-');
        while (slug.Contains("--", StringComparison.Ordinal))
        {
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        }
        return slug.Length == 0 ? "app" : slug[..Math.Min(40, slug.Length)];
    }
}
