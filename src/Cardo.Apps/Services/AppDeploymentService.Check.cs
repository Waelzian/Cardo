using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentService
{
    public async Task<AppCheckResponse> CheckAsync(
        Guid id,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await db.AppDeployments
                             .FirstOrDefaultAsync(
                                 x => x.Id == id && x.DeletedAt == null && x.EnvironmentId == envContext.EnvironmentId,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("应用部署");

        var revision = deployment.TargetRevisionId is null
            ? null
            : await db.AppDeploymentRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == deployment.TargetRevisionId, cancellationToken);

        var now = clock.UtcNow;
        AppCheckResponse response;

        if (revision is null)
        {
            response = new AppCheckResponse(now, false, "部署没有目标修订。", null, [], []);
        }
        else
        {
            var requestId = Guid.NewGuid().ToString("N");
            try
            {
                var message = await agentGateway.RequestAppInspectionAsync(
                    deployment.NodeId,
                    requestId,
                    new Cardo.Agent.V1.ServerMessage
                    {
                        InspectAppDeployment = new Cardo.Agent.V1.InspectAppDeployment
                        {
                            DeploymentId = deployment.Id.ToString(),
                            RequestId = requestId,
                        },
                    },
                    cancellationToken);

                if (message.PayloadCase == Cardo.Agent.V1.AgentMessage.PayloadOneofCase.AppInspectionResult)
                {
                    response = Compare(revision, message.AppInspectionResult, now);
                }
                else
                {
                    response = new AppCheckResponse(
                        now,
                        false,
                        "代理没有返回检查结果。",
                        message.AgentError?.Message ?? "unknown_response",
                        [],
                        []);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is BusinessErrorException or OperationCanceledException)
            {
                response = new AppCheckResponse(
                    now,
                    false,
                    "无法连接节点代理。",
                    ex.Message,
                    [],
                    []);
            }
        }

        deployment.LastCheckedAt = now;
        deployment.LastCheckJson = AppDeploymentMapper.SerializeCheck(response);
        deployment.Health = response.Ok
            ? AppDeploymentHealths.Healthy
            : response.Containers.Count == 0
                ? AppDeploymentHealths.Offline
                : AppDeploymentHealths.Degraded;
        deployment.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "app.deployment.checked",
            actor.Id,
            actor.Name,
            "app_deployment",
            id.ToString(),
            JsonSerializer.Serialize(new { ok = response.Ok, diffs = response.Diffs.Count }),
            actor.IpAddress,
            cancellationToken);

        return response;
    }

    public static void EnsureConstraints(AppPackageManifest manifest, AppNodePlacement node)
    {
        if (!string.Equals(manifest.Spec.Constraints.Os, node.Os, StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessErrorException.ConflictWithDetails(
                "node_unsupported",
                $"节点操作系统 {node.Os ?? "未知"} 与应用要求的 {manifest.Spec.Constraints.Os} 不一致。",
                new Dictionary<string, object?>
                {
                    ["os"] = node.Os,
                    ["required"] = manifest.Spec.Constraints.Os,
                });
        }

        if (string.IsNullOrWhiteSpace(node.Arch)
            || !manifest.Spec.Constraints.Arch.Contains(node.Arch, StringComparer.OrdinalIgnoreCase))
        {
            throw BusinessErrorException.ConflictWithDetails(
                "node_unsupported",
                $"节点架构 {node.Arch ?? "未知"} 不在应用支持范围。",
                new Dictionary<string, object?>
                {
                    ["arch"] = node.Arch,
                    ["supported"] = manifest.Spec.Constraints.Arch,
                });
        }

        var nodeTags = AppPlacementService.ReadStringArray(node.Tags);
        var missing = manifest.Spec.Constraints.Tags
            .Where(x => !nodeTags.Contains(x, StringComparer.Ordinal))
            .ToList();
        if (missing.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "node_not_eligible",
                $"节点缺少应用要求的标签：{string.Join('、', missing)}。",
                new Dictionary<string, object?> { ["missingTags"] = missing });
        }
    }

    private AppCheckResponse Compare(
        AppDeploymentRevision revision,
        Cardo.Agent.V1.AppInspectionResult result,
        DateTimeOffset now)
    {
        var plan = JsonSerializer.Deserialize<AppPlan>(
                       revision.PlanTemplateJson, AppPackageManifestParser.JsonOptions)
                   ?? throw new InvalidOperationException("部署计划模板为空。");

        var actual = result.Containers.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var diffs = new List<string>();

        foreach (var expected in plan.Containers)
        {
            if (!actual.TryGetValue(expected.Name, out var container))
            {
                diffs.Add($"缺少容器 {expected.Name}");
                continue;
            }

            if (!string.Equals(container.State, "running", StringComparison.Ordinal))
            {
                diffs.Add($"容器 {expected.Name} 状态为 {container.State}");
            }

            if (string.Equals(container.Health, "unhealthy", StringComparison.Ordinal))
            {
                diffs.Add($"容器 {expected.Name} 健康检查失败");
            }
            else if (string.Equals(container.Health, "starting", StringComparison.Ordinal))
            {
                diffs.Add($"容器 {expected.Name} 健康检查尚未通过");
            }

            if (!SameImage(expected.Image, container.Image))
            {
                diffs.Add($"容器 {expected.Name} 镜像为 {container.Image}，期望 {expected.Image}");
            }
        }

        foreach (var expected in plan.Processes)
        {
            if (!actual.TryGetValue(expected.Name, out var process))
            {
                diffs.Add($"缺少进程 {expected.Alias}");
                continue;
            }

            if (!string.Equals(process.State, "running", StringComparison.Ordinal))
            {
                diffs.Add($"进程 {expected.Alias} 状态为 {process.State}");
            }

            if (string.Equals(process.Health, "unhealthy", StringComparison.Ordinal))
            {
                diffs.Add($"进程 {expected.Alias} 健康检查失败");
            }
            else if (string.Equals(process.Health, "starting", StringComparison.Ordinal))
            {
                diffs.Add($"进程 {expected.Alias} 健康检查尚未通过");
            }
        }

        var containers = result.Containers
            .Select(x => new AppContainerState(
                x.Name,
                x.ContainerId,
                x.State,
                string.IsNullOrWhiteSpace(x.Health) ? null : x.Health,
                x.Image,
                x.StartedAtUnix > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(x.StartedAtUnix)
                    : null))
            .ToList();

        var ok = result.Ok && diffs.Count == 0;
        return new AppCheckResponse(
            now,
            ok,
            ok ? "与目标修订一致。" : $"{diffs.Count} 项差异。",
            string.IsNullOrWhiteSpace(result.Error) ? null : result.Error,
            containers,
            diffs);
    }

    private static bool SameImage(string expected, string actual)
    {
        static string Normalize(string image)
        {
            var value = image.Trim();
            foreach (var prefix in new[] { "docker.io/library/", "docker.io/", "library/" })
            {
                if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return value[prefix.Length..];
                }
            }

            return value;
        }

        return string.Equals(Normalize(expected), Normalize(actual), StringComparison.OrdinalIgnoreCase);
    }

    private async Task TryDispatchAsync(Guid nodeId, CancellationToken cancellationToken)
    {
        try
        {
            await dispatcher.DispatchQueuedAsync(nodeId, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "立即下发应用部署到节点 {NodeId} 失败，等待后台补发。", nodeId);
        }
    }
}
