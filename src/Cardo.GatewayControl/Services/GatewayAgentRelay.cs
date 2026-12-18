using System.Text.Json;
using Cardo.Agent.V1;

namespace Cardo.GatewayControl.Services;

public static class GatewayAgentRelayUri
{
    public const string Scheme = "agent-relay";
    private const string Prefix = "agent-relay://";

    public static string Build(Guid agentId) => $"{Prefix}{agentId:D}";

    public static bool TryParse(string? url, out Guid agentId)
    {
        agentId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(url)
            || !url.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var raw = url[Prefix.Length..].TrimEnd('/');
        return Guid.TryParse(raw, out agentId);
    }
}

public sealed record ApisixRelayResponse(
    int StatusCode,
    string Body,
    string? ServerHeader,
    string? TransportError);

public sealed record NetworkProbeResult(
    bool Reachable,
    long LatencyMs,
    string? Error,
    string Via);

/// <summary>
/// 经由已在线的 GatewayAgent 双向 gRPC Session 转发即时请求（APISIX Admin API / 网络连通性探测）。
/// 控制面无需主动连接节点，从而穿透 NAT、隧道与只允许出站防火墙。
/// </summary>
public sealed class GatewayAgentRelay(GatewayAgentSessionHub sessionHub)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ApisixRelayResponse> InvokeApisixAdminAsync(
        Guid agentId,
        HttpMethod method,
        string relativePath,
        string? apiKey,
        string? body,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var effectiveTimeout = timeout <= TimeSpan.Zero || timeout == Timeout.InfiniteTimeSpan
            ? TimeSpan.FromSeconds(10)
            : timeout;

        var payloadJson = JsonSerializer.Serialize(new
        {
            method = method.Method,
            path = relativePath,
            body,
            apiKey,
            timeoutMs = (int)Math.Clamp(effectiveTimeout.TotalMilliseconds, 500, 30_000),
        }, JsonOptions);

        var (result, transportError) = await DispatchEphemeralAsync(
            agentId,
            "apisix.admin",
            payloadJson,
            effectiveTimeout + TimeSpan.FromSeconds(2),
            cancellationToken);

        if (transportError is not null || result is null)
        {
            return new ApisixRelayResponse(0, string.Empty, null, transportError ?? "网关代理转发失败。");
        }

        if (!string.Equals(result.Status, "succeeded", StringComparison.OrdinalIgnoreCase))
        {
            return new ApisixRelayResponse(
                0,
                string.Empty,
                null,
                string.IsNullOrWhiteSpace(result.Error) ? result.ErrorCode : result.Error);
        }

        try
        {
            using var doc = JsonDocument.Parse(result.ResultJson);
            var root = doc.RootElement;
            var statusCode = root.TryGetProperty("statusCode", out var codeEl) ? codeEl.GetInt32() : 0;
            var respBody = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;
            var serverHeader = root.TryGetProperty("serverHeader", out var srvEl) ? srvEl.GetString() : null;
            return new ApisixRelayResponse(statusCode, respBody, serverHeader, null);
        }
        catch (JsonException ex)
        {
            return new ApisixRelayResponse(0, string.Empty, null, $"解析代理返回失败：{ex.Message}");
        }
    }

    public async Task<NetworkProbeResult> ProbeNetworkAsync(
        Guid agentId,
        string host,
        int port,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        var boundedMs = Math.Clamp(timeoutMs <= 0 ? 3000 : timeoutMs, 200, 5000);
        var payloadJson = JsonSerializer.Serialize(new
        {
            host,
            port,
            timeoutMs = boundedMs,
        }, JsonOptions);

        var (result, transportError) = await DispatchEphemeralAsync(
            agentId,
            "network.probe",
            payloadJson,
            TimeSpan.FromMilliseconds(boundedMs + 2000),
            cancellationToken);

        if (transportError is not null || result is null)
        {
            return new NetworkProbeResult(false, 0, transportError ?? "网关代理离线。", "agent");
        }

        if (!string.Equals(result.Status, "succeeded", StringComparison.OrdinalIgnoreCase))
        {
            return new NetworkProbeResult(
                false,
                0,
                string.IsNullOrWhiteSpace(result.Error) ? result.ErrorCode : result.Error,
                "agent");
        }

        try
        {
            using var doc = JsonDocument.Parse(result.ResultJson);
            var root = doc.RootElement;
            var reachable = root.TryGetProperty("reachable", out var rEl) && rEl.GetBoolean();
            var latencyMs = root.TryGetProperty("latencyMs", out var lEl) ? lEl.GetInt64() : 0;
            var error = root.TryGetProperty("error", out var eEl) ? eEl.GetString() : null;
            return new NetworkProbeResult(reachable, latencyMs, error, "agent");
        }
        catch (JsonException ex)
        {
            return new NetworkProbeResult(false, 0, $"解析探测结果失败：{ex.Message}", "agent");
        }
    }

    private async Task<(GatewayCommandResult? Result, string? Error)> DispatchEphemeralAsync(
        Guid agentId,
        string kind,
        string payloadJson,
        TimeSpan waitTimeout,
        CancellationToken cancellationToken)
    {
        if (!sessionHub.TryGetConnection(agentId, out var connection) || connection is null)
        {
            return (null, "网关代理当前不在线。");
        }

        if (connection.IsDraining || connection.IsTerminated)
        {
            return (null, "网关代理正在排空或已断开。");
        }

        var commandId = Guid.NewGuid().ToString("N");
        var tcs = new TaskCompletionSource<GatewayCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!connection.TryRegisterEphemeral(commandId, tcs))
        {
            return (null, "网关代理会话不可用。");
        }

        try
        {
            var deadline = DateTimeOffset.UtcNow.Add(waitTimeout);
            await connection.WriteAsync(new ServerMessage
            {
                GatewayCommand = new GatewayCommand
                {
                    CommandId = commandId,
                    Kind = kind,
                    PayloadJson = payloadJson,
                    DeadlineUnixMs = deadline.ToUnixTimeMilliseconds(),
                    IdempotencyKey = commandId,
                },
            }, cancellationToken);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(waitTimeout);
            var completed = await tcs.Task.WaitAsync(timeout.Token);
            return (completed, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return (null, "网关代理响应超时。");
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
        finally
        {
            connection.RemoveEphemeral(commandId);
        }
    }
}
