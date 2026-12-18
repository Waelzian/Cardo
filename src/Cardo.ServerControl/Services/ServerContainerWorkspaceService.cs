using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 容器工作台：一次请求/一次回包地调用代理 ContainerOps，结果按同一 JSON 契约反序列化。
/// 写操作由端点层做权限与 step-up 控制，本服务只做参数校验与错误映射。
/// </summary>
public sealed partial class ServerContainerWorkspaceService(CardoDbContext db, ServerAgentSessionHub hub)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);

    /// <summary>镜像拉取与 Stack 部署可能远超常规操作，给足 20 分钟。</summary>
    private static readonly TimeSpan LongTimeout = TimeSpan.FromMinutes(20);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<ServerContainerSummary>> ListContainersAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => await ExecuteAsync<IReadOnlyList<ServerContainerSummary>>(
            serverId,
            "container.list",
            string.Empty,
            null,
            cancellationToken) ?? [];

    public async Task<ServerContainerDetail> InspectAsync(
        Guid serverId,
        string containerId,
        CancellationToken cancellationToken)
        => await ExecuteRequiredAsync<ServerContainerDetail>(
            serverId,
            "container.inspect",
            RequireTarget(containerId, 128),
            null,
            cancellationToken);

    public async Task<ServerContainerStats> StatsAsync(
        Guid serverId,
        string containerId,
        CancellationToken cancellationToken)
        => await ExecuteRequiredAsync<ServerContainerStats>(
            serverId,
            "container.stats",
            RequireTarget(containerId, 128),
            null,
            cancellationToken);

    public Task<ServerContainerOperationResult> ContainerActionAsync(
        Guid serverId,
        string containerId,
        string action,
        object? payload,
        CancellationToken cancellationToken)
    {
        var target = RequireTarget(containerId, 128);
        var operation = action switch
        {
            "start" => "container.start",
            "stop" => "container.stop",
            "restart" => "container.restart",
            "pause" => "container.pause",
            "unpause" => "container.unpause",
            "remove" => "container.remove",
            _ => throw BusinessErrorException.Invalid("container_action_invalid", "不支持的容器动作。"),
        };

        return ExecuteOperationAsync(serverId, operation, target, payload, cancellationToken);
    }

    public async Task<IReadOnlyList<ServerImageSummary>> ListImagesAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => await ExecuteAsync<IReadOnlyList<ServerImageSummary>>(
            serverId,
            "image.list",
            string.Empty,
            null,
            cancellationToken) ?? [];

    public Task<ServerContainerOperationResult> PullImageAsync(
        Guid serverId,
        PullServerImageRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reference) || request.Reference.Trim().Length > 300)
        {
            throw BusinessErrorException.InvalidField(
                "image_reference_invalid",
                "reference",
                "镜像引用必须为 1 到 300 个字符。");
        }

        var payload = new
        {
            reference = request.Reference.Trim(),
            registry = string.IsNullOrWhiteSpace(request.RegistryServer) && string.IsNullOrWhiteSpace(request.Username)
                ? null
                : new
                {
                    serverAddress = request.RegistryServer?.Trim(),
                    username = request.Username?.Trim(),
                    password = request.Password,
                },
        };

        return ExecuteOperationAsync(serverId, "image.pull", payload.reference, payload, cancellationToken);
    }

    public Task<ServerContainerOperationResult> TagImageAsync(
        Guid serverId,
        TagServerImageRequest request,
        CancellationToken cancellationToken)
    {
        var source = RequireTarget(request.Source, 300);
        var target = RequireTarget(request.Target, 300);
        return ExecuteOperationAsync(
            serverId,
            "image.tag",
            target,
            new { source, target },
            cancellationToken);
    }

    public Task<ServerContainerOperationResult> RemoveImageAsync(
        Guid serverId,
        string reference,
        CancellationToken cancellationToken)
        => ExecuteOperationAsync(
            serverId,
            "image.remove",
            RequireTarget(reference, 300),
            null,
            cancellationToken);

    public Task<ServerContainerOperationResult> PruneImagesAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => ExecuteOperationAsync(serverId, "image.prune", string.Empty, null, cancellationToken);


    internal async Task<ServerContainerOperationResult> ExecuteOperationAsync(
        Guid serverId,
        string operation,
        string target,
        object? payload,
        CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync<JsonElement>(
            serverId,
            operation,
            target,
            payload,
            cancellationToken);

        var message = result.ValueKind == JsonValueKind.Object
                      && result.TryGetProperty("message", out var messageElement)
                      && messageElement.ValueKind == JsonValueKind.String
            ? messageElement.GetString() ?? string.Empty
            : string.Empty;

        var deleted = result.ValueKind == JsonValueKind.Object
                      && result.TryGetProperty("deleted", out var deletedElement)
                      && deletedElement.ValueKind == JsonValueKind.Array
            ? deletedElement.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString()!)
                .ToList()
            : null;

        return new ServerContainerOperationResult(message, deleted);
    }

    private async Task<T> ExecuteRequiredAsync<T>(
        Guid serverId,
        string operation,
        string target,
        object? payload,
        CancellationToken cancellationToken)
        => await ExecuteAsync<T>(serverId, operation, target, payload, cancellationToken)
           ?? throw new BusinessErrorException(502, "agent_response_empty", "代理返回了空结果。");

    private async Task<T?> ExecuteAsync<T>(
        Guid serverId,
        string operation,
        string target,
        object? payload,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);

        if (server.Status != Data.Entities.ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止容器操作。");
        }

        if (server.ReadOnly && !IsReadOnlyOperation(operation))
        {
            throw new BusinessErrorException(409, "server_read_only", "服务器处于只读模式，禁止容器写操作。");
        }

        var requestId = Guid.NewGuid().ToString("N");
        var message = new ServerMessage
        {
            ContainerOpsRequest = new ContainerOpsRequest
            {
                RequestId = requestId,
                Operation = operation,
                Target = target,
                PayloadJson = payload is null ? string.Empty : JsonSerializer.Serialize(payload, Json),
            },
        };

        var timeout = operation is "image.pull" or "stack.deploy" or "stack.remove"
            ? LongTimeout
            : Timeout;
        var response = await hub.RequestAsync(serverId, requestId, message, timeout, cancellationToken);
        if (response.PayloadCase != AgentMessage.PayloadOneofCase.ContainerOpsResult)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的容器结果。");
        }

        var result = response.ContainerOpsResult;
        if (!result.Success || !string.IsNullOrWhiteSpace(result.Error))
        {
            throw MapError(result.ErrorCode, result.Error);
        }

        if (string.IsNullOrWhiteSpace(result.ResultJson))
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(result.ResultJson, Json);
        }
        catch (JsonException)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回的容器结果无法解析。");
        }
    }

    private static bool IsReadOnlyOperation(string operation)
        => operation is "container.list" or "container.inspect" or "container.stats"
            or "image.list" or "volume.list" or "network.list"
            or "stack.list" or "stack.validate";

    private static BusinessErrorException MapError(string? code, string? message)
    {
        var text = string.IsNullOrWhiteSpace(message) ? "容器操作失败。" : message;
        return (code ?? string.Empty) switch
        {
            "not_supported" => new BusinessErrorException(409, "not_supported", text),
            "docker_unavailable" => new BusinessErrorException(409, "docker_unavailable", text),
            "invalid_request" => new BusinessErrorException(400, "invalid_request", text),
            "not_found" => new BusinessErrorException(404, "container_not_found", text),
            "port_in_use" => new BusinessErrorException(409, "port_in_use", text),
            "timeout" => new BusinessErrorException(504, "agent_timeout", text),
            _ => new BusinessErrorException(502, "container_op_failed", text),
        };
    }

    private static void RequireYaml(string? yaml)
    {
        if (string.IsNullOrWhiteSpace(yaml) || yaml.Length > 256 * 1024)
        {
            throw BusinessErrorException.InvalidField(
                "stack_yaml_invalid",
                "yaml",
                "Compose 内容不能为空且不能超过 256KB。");
        }
    }

    private static string RequireTarget(string? value, int maxLength)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length is 0 || trimmed.Length > maxLength)
        {
            throw BusinessErrorException.Invalid("invalid_request", "目标标识不合法。");
        }

        return trimmed;
    }
}
