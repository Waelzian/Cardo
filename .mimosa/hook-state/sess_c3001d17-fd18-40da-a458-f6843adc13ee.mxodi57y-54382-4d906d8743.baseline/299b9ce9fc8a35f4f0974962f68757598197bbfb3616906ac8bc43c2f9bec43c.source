using System.Text.Json;
using Cardo.Data;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerContainerWorkspaceService
{
    public async Task<IReadOnlyList<ServerStackSummary>> ListStacksAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => await ExecuteAsync<IReadOnlyList<ServerStackSummary>>(
            serverId,
            "stack.list",
            string.Empty,
            null,
            cancellationToken) ?? [];

    public async Task<ValidateServerStackResponse> ValidateStackAsync(
        Guid serverId,
        DeployServerStackRequest request,
        CancellationToken cancellationToken)
    {
        RequireYaml(request.Yaml);
        var result = await ExecuteAsync<Dictionary<string, List<string>>>(
            serverId,
            "stack.validate",
            string.Empty,
            new { yaml = request.Yaml },
            cancellationToken);

        return new ValidateServerStackResponse(result?.GetValueOrDefault("warnings") ?? []);
    }

    public Task<ServerStackSummary> DeployStackAsync(
        Guid serverId,
        string name,
        DeployServerStackRequest request,
        CancellationToken cancellationToken)
    {
        var stack = RequireTarget(name, 63);
        RequireYaml(request.Yaml);

        return ExecuteRequiredAsync<ServerStackSummary>(
            serverId,
            "stack.deploy",
            stack,
            new
            {
                yaml = request.Yaml,
                purgeVolumes = request.PurgeVolumes,
                registry = string.IsNullOrWhiteSpace(request.RegistryServer) && string.IsNullOrWhiteSpace(request.Username)
                    ? null
                    : new
                    {
                        serverAddress = request.RegistryServer?.Trim(),
                        username = request.Username?.Trim(),
                        password = request.Password,
                    },
            },
            cancellationToken);
    }

    public Task<ServerContainerOperationResult> StackActionAsync(
        Guid serverId,
        string name,
        string action,
        bool purgeVolumes,
        CancellationToken cancellationToken)
    {
        var operation = action switch
        {
            "start" => "stack.start",
            "stop" => "stack.stop",
            "remove" => "stack.remove",
            _ => throw BusinessErrorException.Invalid("stack_action_invalid", "不支持的 Stack 动作。"),
        };

        var payload = action == "remove" ? new { purgeVolumes } : null;
        return ExecuteOperationAsync(
            serverId,
            operation,
            RequireTarget(name, 63),
            payload,
            cancellationToken);
    }
}
