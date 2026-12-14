using System.Security.Cryptography;
using System.Text;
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
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署级四层监听档案：期望 stream_proxy 条目、结构校验、代理应用、漂移与回滚。
/// 证书由 ssls 资源按 SNI 提供，本服务不保存证书材料。
/// </summary>
public sealed class StreamProfileService(
    CardoDbContext db,
    IGatewayDataPlane apisix,
    DeploymentCredentialStore credentials,
    Apisix.IGatewayAdminEndpointSelector adminEndpoints,
    AuditEventWriter audit,
    IOptions<GatewayAgentOptions> agentOptions,
    IClock clock)
{
    public async Task<StreamProfileResponse> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var profile = await db.GatewayStreamProfiles
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        if (profile is { Status: StreamProfileStatuses.Applied or StreamProfileStatuses.Drift })
        {
            var agents = await db.GatewayAgents
                .Where(x => x.DeploymentId == deploymentId && x.Status == GatewayAgentStatuses.Active)
                .ToListAsync(cancellationToken);

            var compared = false;
            var drifted = false;

            foreach (var agent in agents)
            {
                if (!HasStreamProxy(agent.Capabilities))
                {
                    continue;
                }

                compared = true;
                if (!string.Equals(
                        HashListeners(ParseActualListeners(agent.Capabilities)),
                        profile.AppliedHash,
                        StringComparison.Ordinal))
                {
                    drifted = true;
                    break;
                }
            }

            if (compared && drifted && profile.Status != StreamProfileStatuses.Drift)
            {
                profile.Status = StreamProfileStatuses.Drift;
                profile.UpdatedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }
            else if (compared && !drifted && profile.Status == StreamProfileStatuses.Drift)
            {
                profile.Status = StreamProfileStatuses.Applied;
                profile.UpdatedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        return ToResponse(deploymentId, profile);
    }

    public async Task<StreamProfileResponse> UpdateAsync(
        Guid deploymentId,
        StreamProfileUpdateRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var listeners = NormalizeListeners(request.Listeners);

        var profile = await db.GatewayStreamProfiles
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        if (profile is null)
        {
            profile = new GatewayStreamProfile
            {
                DeploymentId = deploymentId,
                Listeners = listeners.ToJsonString(),
                Revision = 1,
                Status = StreamProfileStatuses.Draft,
                UpdatedBy = actor.Id,
                UpdatedAt = clock.UtcNow,
            };
            db.GatewayStreamProfiles.Add(profile);
        }
        else
        {
            RowVersion.Apply(db, profile, request.Version);
            profile.Listeners = listeners.ToJsonString();
            profile.Revision += 1;
            profile.Status = StreamProfileStatuses.Draft;
            profile.UpdatedBy = actor.Id;
            profile.UpdatedAt = clock.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.stream_profile.saved",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { revision = profile.Revision, listeners = listeners.ToJsonString() }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(deploymentId, profile);
    }

    public async Task<StreamProfileApplyResponse> ApplyAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);
        var profile = await db.GatewayStreamProfiles
                          .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken)
                      ?? throw BusinessErrorException.Conflict("stream_profile_invalid", "请先保存四层监听配置。");

        if (profile.Status == StreamProfileStatuses.Applying)
        {
            throw BusinessErrorException.Conflict("stream_profile_in_progress", "四层监听正在应用。");
        }

        var listeners = ParseListeners(profile.Listeners);
        ValidateStructural(listeners);
        await ValidateCertificatesAsync(deploymentId, listeners, cancellationToken);
        await ValidateRoutesAsync(deployment, listeners, cancellationToken);

        var agents = await SelectAgentsAsync(deploymentId, cancellationToken);
        var now = clock.UtcNow;
        profile.Status = StreamProfileStatuses.Applying;
        profile.LastError = null;
        profile.UpdatedAt = now;

        var commandIds = new List<Guid>();

        foreach (var agent in agents)
        {
            var command = new GatewayAgentCommand
            {
                Id = Guid.CreateVersion7(),
                AgentId = agent.Id,
                DeploymentId = deploymentId,
                Kind = AgentCommandKinds.StreamApplyProfile,
                Payload = new JsonObject
                {
                    ["action"] = "apply",
                    ["revision"] = profile.Revision,
                    ["listeners"] = JsonNode.Parse(profile.Listeners),
                }.ToJsonString(),
                Status = AgentCommandStatuses.Queued,
                CreatedAt = now,
            };

            db.GatewayAgentCommands.Add(command);
            commandIds.Add(command.Id);
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.stream_profile.applying",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { revision = profile.Revision, agents = agents.Count }),
            actor.IpAddress,
            cancellationToken);

        return new StreamProfileApplyResponse(deploymentId, profile.Revision, profile.Status, commandIds);
    }

    public async Task<StreamProfileApplyResponse> RollbackAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var profile = await db.GatewayStreamProfiles
                          .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken)
                      ?? throw BusinessErrorException.Conflict("stream_profile_invalid", "没有四层监听配置。");

        var agents = await SelectAgentsAsync(deploymentId, cancellationToken);
        var now = clock.UtcNow;
        var commandIds = new List<Guid>();

        foreach (var agent in agents)
        {
            var command = new GatewayAgentCommand
            {
                Id = Guid.CreateVersion7(),
                AgentId = agent.Id,
                DeploymentId = deploymentId,
                Kind = AgentCommandKinds.StreamApplyProfile,
                Payload = new JsonObject
                {
                    ["action"] = "rollback",
                    ["revision"] = profile.Revision,
                }.ToJsonString(),
                Status = AgentCommandStatuses.Queued,
                CreatedAt = now,
            };

            db.GatewayAgentCommands.Add(command);
            commandIds.Add(command.Id);
        }

        profile.Status = StreamProfileStatuses.Applying;
        profile.LastError = null;
        profile.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.stream_profile.rollback_requested",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);

        return new StreamProfileApplyResponse(deploymentId, profile.Revision, profile.Status, commandIds);
    }

    public async Task<StreamProfileResponse> ImportAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var agent = await SelectAgentsAsync(deploymentId, cancellationToken);

        var capabilities = agent.FirstOrDefault()?.Capabilities ?? "{}";
        var listeners = ParseActualListeners(capabilities);
        var existing = await db.GatewayStreamProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);
        var request = new StreamProfileUpdateRequest(
            listeners,
            existing is null ? null : RowVersion.Read(db, existing));

        return await UpdateAsync(deploymentId, request, actor, cancellationToken);
    }

    public async Task FinalizeApplyAsync(
        GatewayStreamProfile profile,
        CancellationToken cancellationToken)
    {
        var commands = await db.GatewayAgentCommands
            .Where(x => x.DeploymentId == profile.DeploymentId
                        && x.Kind == AgentCommandKinds.StreamApplyProfile
                        && x.CreatedAt >= profile.UpdatedAt.AddSeconds(-2))
            .ToListAsync(cancellationToken);

        if (commands.Count == 0 || commands.Any(x => !AgentCommandStatuses.IsTerminal(x.Status)))
        {
            return;
        }

        var failed = commands.Where(x => x.Status != AgentCommandStatuses.Succeeded).ToList();
        var now = clock.UtcNow;

        var rollback = commands.All(x => PayloadAction(x.Payload) == "rollback");

        if (failed.Count == 0 && rollback)
        {
            profile.Status = StreamProfileStatuses.Draft;
            profile.AppliedRevision = null;
            profile.AppliedAt = null;
            profile.AppliedHash = null;
            profile.LastError = null;
            await db.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                "gateway.stream_profile.rolled_back",
                null,
                "system",
                "gateway_deployment",
                profile.DeploymentId.ToString(),
                null,
                null,
                cancellationToken);
            return;
        }

        if (failed.Count > 0)
        {
            profile.Status = StreamProfileStatuses.Failed;
            profile.LastError = string.Join(
                "；",
                failed.Select(x => x.Error ?? x.Status));
            await db.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                "gateway.stream_profile.apply_failed",
                null,
                "system",
                "gateway_deployment",
                profile.DeploymentId.ToString(),
                profile.LastError,
                null,
                cancellationToken);
            return;
        }

        try
        {
            await VerifyStreamModeAsync(profile.DeploymentId, cancellationToken);
            profile.Status = StreamProfileStatuses.Applied;
            profile.AppliedRevision = profile.Revision;
            profile.AppliedHash = HashListeners(ParseListeners(profile.Listeners));
            profile.AppliedAt = now;
            profile.LastError = null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            profile.Status = StreamProfileStatuses.Failed;
            profile.LastError = ex.Message.Length <= 2000 ? ex.Message : ex.Message[..2000];
        }

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            profile.Status == StreamProfileStatuses.Applied
                ? "gateway.stream_profile.applied"
                : "gateway.stream_profile.apply_failed",
            null,
            "system",
            "gateway_deployment",
            profile.DeploymentId.ToString(),
            JsonSerializer.Serialize(new { revision = profile.Revision, status = profile.Status }),
            null,
            cancellationToken);
    }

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

    private async Task<IReadOnlyList<GatewayAgent>> SelectAgentsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var offlineAfter = clock.UtcNow.AddSeconds(-agentOptions.Value.OfflineAfterSeconds);
        var agents = await db.GatewayAgents
            .Where(x => x.DeploymentId == deploymentId && x.Status == GatewayAgentStatuses.Active)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        if (agents.Count == 0)
        {
            throw BusinessErrorException.Conflict("stream_profile_agent_offline", "没有可用代理。");
        }

        var offline = agents.Where(x => x.LastSeenAt is null || x.LastSeenAt < offlineAfter).ToList();

        if (offline.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "stream_profile_agent_offline",
                $"代理离线：{string.Join('、', offline.Select(x => x.Name))}。");
        }

        return agents;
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

    private static bool HasStreamProxy(string capabilities)
    {
        try
        {
            using var document = JsonDocument.Parse(capabilities);
            return document.RootElement.TryGetProperty("streamProxy", out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static List<StreamListenerRequest> ParseActualListeners(string capabilities)
    {
        var result = new List<StreamListenerRequest>();

        try
        {
            using var document = JsonDocument.Parse(capabilities);

            if (!document.RootElement.TryGetProperty("streamProxy", out var proxy)
                || proxy.ValueKind != JsonValueKind.Object)
            {
                return result;
            }

            Add(proxy, "tcp", "tcp", result);
            Add(proxy, "udp", "udp", result);
        }
        catch (JsonException)
        {
            return result;
        }

        return result;

        static void Add(JsonElement proxy, string key, string protocol, List<StreamListenerRequest> target)
        {
            if (!proxy.TryGetProperty(key, out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number))
                {
                    target.Add(new StreamListenerRequest(protocol, number, false, false));
                }
                else if (item.ValueKind == JsonValueKind.Object
                         && item.TryGetProperty("addr", out var addr)
                         && addr.TryGetInt32(out var port))
                {
                    target.Add(new StreamListenerRequest(
                        protocol,
                        port,
                        item.TryGetProperty("tls", out var tls) && tls.ValueKind == JsonValueKind.True,
                        item.TryGetProperty("tlsPassthrough", out var pass) && pass.ValueKind == JsonValueKind.True));
                }
            }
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

    private static string? PayloadAction(string payload)
    {
        try
        {
            return JsonNode.Parse(payload)?["action"]?.GetValue<string>();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string HashListeners(string listeners)
        => HashListeners(ParseListeners(listeners));

    private static string HashListeners(IReadOnlyList<StreamListenerRequest> listeners)
    {
        var canonical = string.Join(
            ';',
            listeners
                .OrderBy(x => x.Protocol, StringComparer.Ordinal)
                .ThenBy(x => x.Port)
                .Select(x => $"{x.Protocol}:{x.Port}:{(x.Tls ? 1 : 0)}:{(x.TlsPassthrough ? 1 : 0)}"));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private StreamProfileResponse ToResponse(Guid deploymentId, GatewayStreamProfile? profile)
    {
        if (profile is null)
        {
            return new StreamProfileResponse(
                deploymentId,
                [],
                0,
                StreamProfileStatuses.Draft,
                null,
                null,
                null,
                null);
        }

        return new StreamProfileResponse(
            deploymentId,
            ParseListeners(profile.Listeners),
            profile.Revision,
            profile.Status,
            profile.AppliedRevision,
            profile.AppliedAt,
            profile.LastError,
            RowVersion.Read(db, profile));
    }
}
