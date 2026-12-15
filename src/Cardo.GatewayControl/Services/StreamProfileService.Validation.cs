using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class StreamProfileService
{
    private async Task ValidateRoutesAsync(
        GatewayDeployment deployment,
        IReadOnlyList<StreamListenerRequest> listeners,
        CancellationToken cancellationToken)
    {
        var keys = await credentials.FindAsync(deployment.Id, cancellationToken);

        if (keys is null)
        {
            return;
        }

        try
        {
            var connection = new ApisixConnection(
                await adminEndpoints.ResolveAsync(deployment, cancellationToken),
                keys.AdminKey,
                keys.ViewerKey);
            var routes = await apisix.ListResourcesAsync(connection, ApisixResourceKinds.StreamRoute, cancellationToken);
            var ports = listeners
                .Where(x => x.Protocol == "tcp")
                .Select(x => x.Port)
                .Concat(listeners.Where(x => x.Protocol == "udp").Select(x => x.Port))
                .ToHashSet();

            var missing = routes
                .Select(x => x.Value is JsonObject body && body["server_port"] is JsonValue value
                    && value.TryGetValue<int>(out var port) ? port : 0)
                .Where(x => x > 0 && !ports.Contains(x))
                .Distinct()
                .ToList();

            if (missing.Count > 0)
            {
                throw BusinessErrorException.Conflict(
                    "stream_port_in_use",
                    $"现有 TCP/UDP 接入规则使用端口 {string.Join('、', missing)}，新档案未包含。");
            }
        }
        catch (ApisixException ex) when (ex.StatusCode is 400 or 404)
        {
            // stream 模式尚未启用时 /stream_routes 返回 400；应用档案正是为了启用它。
        }
    }

    private async Task ValidateCertificatesAsync(
        Guid deploymentId,
        IReadOnlyList<StreamListenerRequest> listeners,
        CancellationToken cancellationToken)
    {
        if (!listeners.Any(x => x.Tls))
        {
            return;
        }

        var hasServer = await db.GatewayCertificateBindings.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.Usage == CertificateUsages.Server
                 && x.Status != CertificateBindingStatuses.Failed
                 && x.Status != CertificateBindingStatuses.Blocked,
            cancellationToken);

        if (!hasServer)
        {
            throw BusinessErrorException.Conflict(
                "stream_tls_no_certificate",
                "TLS 监听至少需要一张服务器证书。");
        }
    }

    private async Task VerifyStreamModeAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);
        var keys = await credentials.FindAsync(deploymentId, cancellationToken)
                   ?? throw BusinessErrorException.Conflict("deployment_credential_missing", "部署缺少 Admin 凭据。");

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
        await apisix.ListResourcesAsync(connection, ApisixResourceKinds.StreamRoute, cancellationToken);
    }

    private async Task<GatewayDeployment> LoadDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayDeployments
               .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

    private static List<StreamListenerRequest> ParseListeners(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<StreamListenerRequest>>(
                       json,
                       new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static JsonArray NormalizeListeners(IReadOnlyList<StreamListenerRequest> listeners)
    {
        ValidateStructural(listeners);

        return new JsonArray(listeners
            .OrderBy(x => x.Protocol, StringComparer.Ordinal)
            .ThenBy(x => x.Port)
            .Select(x => (JsonNode?)new JsonObject
            {
                ["protocol"] = x.Protocol,
                ["port"] = x.Port,
                ["tls"] = x.Tls,
                ["tlsPassthrough"] = x.TlsPassthrough,
            })
            .ToArray());
    }

    private static void ValidateStructural(IReadOnlyList<StreamListenerRequest> listeners)
    {
        if (listeners.Count > 16)
        {
            throw BusinessErrorException.Invalid("stream_profile_invalid", "最多 16 个监听。");
        }

        foreach (var listener in listeners)
        {
            if (listener.Protocol is not ("tcp" or "udp"))
            {
                throw BusinessErrorException.Invalid("stream_profile_invalid", "协议只能是 tcp 或 udp。");
            }

            if (listener.Port is < 1 or > 65535)
            {
                throw BusinessErrorException.Invalid("stream_profile_invalid", "端口必须在 1 到 65535 之间。");
            }

            if (listener.Protocol == "udp" && (listener.Tls || listener.TlsPassthrough))
            {
                throw BusinessErrorException.Invalid("stream_profile_invalid", "UDP 监听不支持 TLS。");
            }

            if (listener.Port is 9180 or 9090)
            {
                throw BusinessErrorException.Invalid("stream_profile_invalid", "不能占用 Admin/Control 端口。");
            }
        }

        var duplicates = listeners
            .GroupBy(x => (x.Protocol, x.Port))
            .Where(x => x.Count() > 1)
            .Select(x => $"{x.Key.Protocol}/{x.Key.Port}")
            .ToList();

        if (duplicates.Count > 0)
        {
            throw BusinessErrorException.Invalid(
                "stream_profile_invalid",
                $"监听重复：{string.Join('、', duplicates)}。");
        }
    }
}
