using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>把实例、代理能力清单、端点与证书状态聚合成前端可用的能力矩阵与操作决策。</summary>
public sealed class GatewayInstanceCapabilityService(
    CardoDbContext db,
    IOptions<GatewayAgentOptions> agentOptions,
    IClock clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<GatewayInstanceCapabilityResponse> GetAsync(
        Guid instanceId,
        CancellationToken cancellationToken)
    {
        var instance = await db.GatewayInstances
                           .AsNoTracking()
                           .Include(x => x.Endpoints.Where(e => e.DeletedAt == null))
                           .Include(x => x.Deployment)
                           .FirstOrDefaultAsync(
                               x => x.Id == instanceId && x.DeletedAt == null,
                               cancellationToken)
                       ?? throw BusinessErrorException.NotFound("网关实例");

        var deployment = instance.Deployment
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var agent = await db.GatewayAgents
            .AsNoTracking()
            .Where(x => x.InstanceId == instance.Id && x.Status != GatewayAgentStatuses.Revoked)
            .OrderByDescending(x => x.UpdatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var now = clock.UtcNow;
        var manifestValid = GatewayRuntimeManifestReader.TryParse(
            agent?.Capabilities,
            out var manifest,
            out var manifestError);
        if (!manifestValid)
        {
            manifest = GatewayRuntimeManifest.Empty;
        }
        var agentOnline = IsAgentOnline(agent, now);
        var metricsEndpoint = instance.Endpoints.FirstOrDefault(
            x => x.DeletedAt == null
                 && x.Enabled
                 && x.Role == GatewayEndpointRoles.Metrics);
        var portRange = BuildPortRange(instance);
        var runtime = manifestValid ? manifest.AvailableRuntime() : null;
        var staleAfter = TimeSpan.FromSeconds(
            Math.Max(agentOptions.Value.OfflineAfterSeconds, agentOptions.Value.HeartbeatSeconds * 3));
        var stale = agent is not null
                    && (!agentOnline
                        || instance.ObservedAt is null
                        || instance.ObservedAt < now - staleAfter);

        IReadOnlyList<GatewayInstanceRuntimeCapability> runtimes = manifestValid
            ? manifest.Runtimes
                .Select(x => new GatewayInstanceRuntimeCapability(
                    x.Kind,
                    x.Available,
                    x.ReasonCode,
                    x.EngineName,
                    x.EngineVersion,
                    x.Running,
                    x.Image,
                    x.ResourceRef,
                    x.ConfigPath,
                    x.PluginsPath,
                    x.ConfigWritable,
                    x.PluginsWritable,
                    x.Operations))
                .ToList()
            : [];

        var actions = GatewayInstanceCapabilityEvaluator.Evaluate(
            deployment.Kind,
            deployment.PluginInstallationsEnabled,
            deployment.CertificatePushEnabled,
            instance.Enabled,
            agent is not null,
            agent?.Status,
            agentOnline,
            manifest,
            portRange);

        return new GatewayInstanceCapabilityResponse(
            instance.Id,
            instance.DeploymentId,
            deployment.Kind,
            instance.Name,
            instance.Enabled,
            agent is not null,
            agent?.Id,
            agent?.Name,
            agent?.Status,
            agentOnline,
            instance.ObservedAt,
            agent?.LastSeenAt,
            stale,
            manifestError,
            runtimes,
            portRange,
            new GatewayInstancePluginCapability(
                deployment.PluginInstallationsEnabled,
                runtime?.HasOperation(GatewayRuntimeOperations.PluginInstall) == true,
                runtime?.PluginsWritable == true,
                runtime?.PluginsPath),
            new GatewayInstanceCertificateCapability(
                deployment.CertificatePushEnabled,
                agent?.Status,
                agent?.CertificateSerial,
                agent?.CertificateExpiresAt,
                agent?.ReenrollRequiredAt is not null),
            new GatewayInstanceMetricsCapability(
                metricsEndpoint is not null,
                metricsEndpoint is null ? null : FormatEndpoint(metricsEndpoint),
                metricsEndpoint is null ? GatewayRuntimeReasonCodes.MetricsNotConfigured : null),
            actions);
    }

    private GatewayInstancePortRangeCapability BuildPortRange(GatewayInstance instance)
        => new(
            instance.StreamPortRangeStart,
            instance.StreamPortRangeEnd,
            instance.StreamPortRangeSource,
            instance.RuntimeValidationError,
            ParseMappings(instance.ObservedPortMappings));

    private static List<GatewayPortMapping> ParseMappings(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<GatewayPortMapping>>(value, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private bool IsAgentOnline(GatewayAgent? agent, DateTimeOffset now)
    {
        if (agent is null)
        {
            return false;
        }

        if (agent.Status is not (GatewayAgentStatuses.Active or GatewayAgentStatuses.Draining))
        {
            return false;
        }

        var offlineAfter = now.AddSeconds(-agentOptions.Value.OfflineAfterSeconds);
        return agent.LastSeenAt is { } seen && seen >= offlineAfter;
    }

    private static string FormatEndpoint(GatewayEndpoint endpoint)
    {
        var port = endpoint.Scheme == "https" && endpoint.Port == 443
                   || endpoint.Scheme == "http" && endpoint.Port == 80
            ? string.Empty
            : $":{endpoint.Port}";
        return $"{endpoint.Scheme}://{endpoint.Host}{port}{endpoint.Path}";
    }
}
