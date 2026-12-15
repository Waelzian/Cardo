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

        var plan = await targets.PlanAsync(deploymentId, listeners, cancellationToken);
        var now = clock.UtcNow;
        profile.Status = StreamProfileStatuses.Applying;
        profile.LastError = null;
        profile.UpdatedAt = now;

        var commandIds = new List<Guid>();

        foreach (var target in plan.Targets)
        {
            var command = new GatewayAgentCommand
            {
                Id = Guid.CreateVersion7(),
                AgentId = target.Agent.Id,
                InstanceId = target.Instance?.Id,
                DeploymentId = deploymentId,
                Kind = AgentCommandKinds.StreamApplyProfile,
                Payload = new JsonObject
                {
                    ["action"] = "apply",
                    ["revision"] = profile.Revision,
                    ["instanceId"] = target.Instance?.Id.ToString(),
                    ["listeners"] = JsonNode.Parse(profile.Listeners),
                }.ToJsonString(),
                Status = AgentCommandStatuses.Queued,
                CreatedAt = now,
            };

            db.GatewayAgentCommands.Add(command);
            commandIds.Add(command.Id);
        }

        await db.SaveChangesAsync(cancellationToken);
        sessions.NotifyAgents(plan.Targets.Select(x => x.Agent.Id));

        await audit.WriteAsync(
            "gateway.stream_profile.applying",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new
            {
                revision = profile.Revision,
                agents = plan.Targets.Select(x => x.Agent.Name).ToList(),
                instances = plan.Targets
                    .Where(x => x.Instance is not null)
                    .Select(x => x.Instance!.Name)
                    .ToList(),
                skipped = plan.SkippedInstanceIds,
            }),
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

        var plan = await targets.PlanRollbackAsync(deploymentId, cancellationToken);
        var now = clock.UtcNow;
        var commandIds = new List<Guid>();

        foreach (var target in plan.Targets)
        {
            var command = new GatewayAgentCommand
            {
                Id = Guid.CreateVersion7(),
                AgentId = target.Agent.Id,
                InstanceId = target.Instance?.Id,
                DeploymentId = deploymentId,
                Kind = AgentCommandKinds.StreamApplyProfile,
                Payload = new JsonObject
                {
                    ["action"] = "rollback",
                    ["revision"] = profile.Revision,
                    ["instanceId"] = target.Instance?.Id.ToString(),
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
        sessions.NotifyAgents(plan.Targets.Select(x => x.Agent.Id));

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
}
