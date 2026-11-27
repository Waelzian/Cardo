using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 不安全插件开关的双人审批：发起人与审批人必须不同，双方均通过 MFA；
/// 请求 24 小时过期；关闭只需单人 MFA。开关只影响目录与保存/编译，不直接改数据面。
/// </summary>
public sealed class UnsafePluginService(
    CardoDbContext db,
    DeploymentService deployments,
    AuditEventWriter audit,
    IClock clock)
{
    private static readonly TimeSpan RequestLifetime = TimeSpan.FromHours(24);

    public async Task<UnsafePluginStatusResponse> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var requests = await LoadRequestsAsync(deploymentId, cancellationToken);

        return new UnsafePluginStatusResponse(
            deploymentId,
            deployment.UnsafePluginsEnabled,
            requests.Select(x => ToResponse(x, clock.UtcNow)).ToList());
    }

    public async Task<UnsafePluginRequestResponse> RequestAsync(
        Guid deploymentId,
        UnsafePluginRequestCreate request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);

        if (deployment.UnsafePluginsEnabled)
        {
            throw BusinessErrorException.Conflict(
                "unsafe_plugins_already_enabled",
                "该部署已开启不安全插件。");
        }

        var now = clock.UtcNow;
        var pending = await db.UnsafePluginRequests
            .Where(x => x.DeploymentId == deploymentId && x.Status == UnsafePluginRequestStatuses.Pending)
            .ToListAsync(cancellationToken);

        var active = pending.FirstOrDefault(x => now - x.RequestedAt < RequestLifetime);

        if (active is not null)
        {
            throw BusinessErrorException.Conflict(
                "unsafe_plugin_request_pending",
                "该部署已有待审批的不安全插件请求，请等待另一位管理员审批。");
        }

        foreach (var expired in pending.Where(x => now - x.RequestedAt >= RequestLifetime))
        {
            expired.Status = UnsafePluginRequestStatuses.Expired;
        }

        var actorId = actor.Id
                      ?? throw BusinessErrorException.Invalid(
                          "actor_required",
                          "该操作需要明确的用户身份。");

        var row = new UnsafePluginRequest
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Status = UnsafePluginRequestStatuses.Pending,
            RequestedBy = actorId,
            RequestedAt = now,
            Note = GatewayValidation.OptionalText(request.Note, 1000, "审批说明"),
        };

        db.UnsafePluginRequests.Add(row);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.unsafe_plugins.requested",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { request_id = row.Id }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(new UnsafePluginRequestRow(row, actor.Name ?? "—", null), now);
    }

    public async Task<UnsafePluginStatusResponse> ApproveAsync(
        Guid deploymentId,
        UnsafePluginApproveRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);

        if (deployment.UnsafePluginsEnabled)
        {
            throw BusinessErrorException.Conflict(
                "unsafe_plugins_already_enabled",
                "该部署已开启不安全插件。");
        }

        var row = await db.UnsafePluginRequests
                      .FirstOrDefaultAsync(
                          x => x.Id == request.RequestId && x.DeploymentId == deploymentId,
                          cancellationToken)
                  ?? throw BusinessErrorException.NotFound("不安全插件请求");

        var now = clock.UtcNow;

        if (row.Status != UnsafePluginRequestStatuses.Pending)
        {
            throw BusinessErrorException.Conflict(
                "unsafe_plugin_request_not_pending",
                "该请求已处理或已过期。");
        }

        if (now - row.RequestedAt >= RequestLifetime)
        {
            row.Status = UnsafePluginRequestStatuses.Expired;
            await db.SaveChangesAsync(cancellationToken);
            throw BusinessErrorException.Conflict(
                "request_expired",
                "该请求已超过 24 小时，请重新发起。");
        }

        if (row.RequestedBy == actor.Id)
        {
            throw BusinessErrorException.Conflict(
                "unsafe_plugin_self_approval",
                "发起人不能审批自己的请求，请由另一位具有 gateway.write 权限的管理员审批。");
        }

        row.Status = UnsafePluginRequestStatuses.Approved;
        row.ApprovedBy = actor.Id;
        row.ApprovedAt = now;
        deployment.UnsafePluginsEnabled = true;
        deployment.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "gateway.unsafe_plugins.enabled",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { request_id = row.Id, requested_by = row.RequestedBy }),
            actor.IpAddress,
            cancellationToken);

        return await GetAsync(deploymentId, cancellationToken);
    }

    public async Task<UnsafePluginStatusResponse> DisableAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var now = clock.UtcNow;

        deployment.UnsafePluginsEnabled = false;
        deployment.UpdatedAt = now;

        var pending = await db.UnsafePluginRequests
            .Where(x => x.DeploymentId == deploymentId && x.Status == UnsafePluginRequestStatuses.Pending)
            .ToListAsync(cancellationToken);

        foreach (var row in pending)
        {
            row.Status = UnsafePluginRequestStatuses.Rejected;
            row.ApprovedBy = actor.Id;
            row.ApprovedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "gateway.unsafe_plugins.disabled",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);

        return await GetAsync(deploymentId, cancellationToken);
    }

    private async Task<IReadOnlyList<UnsafePluginRequestRow>> LoadRequestsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.UnsafePluginRequests
            .Where(x => x.DeploymentId == deploymentId)
            .OrderByDescending(x => x.RequestedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        var userIds = rows
            .SelectMany(x => new[] { (Guid?)x.RequestedBy, x.ApprovedBy })
            .Where(x => x is not null)
            .Select(x => x!.Value)
            .Distinct()
            .ToList();

        var users = await db.Users
            .AsNoTracking()
            .Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName.Length > 0 ? x.DisplayName : x.UserName, cancellationToken);

        return rows
            .Select(x => new UnsafePluginRequestRow(
                x,
                users.GetValueOrDefault(x.RequestedBy) ?? x.RequestedBy.ToString(),
                x.ApprovedBy is { } approved ? users.GetValueOrDefault(approved) ?? approved.ToString() : null))
            .ToList();
    }

    private static UnsafePluginRequestResponse ToResponse(
        UnsafePluginRequestRow row,
        DateTimeOffset now)
    {
        var status = row.Request.Status == UnsafePluginRequestStatuses.Pending
                     && now - row.Request.RequestedAt >= RequestLifetime
            ? UnsafePluginRequestStatuses.Expired
            : row.Request.Status;

        return new UnsafePluginRequestResponse(
            row.Request.Id,
            status,
            row.Request.RequestedBy,
            row.RequestedByName,
            row.Request.RequestedAt,
            row.Request.ApprovedBy,
            row.ApprovedByName,
            row.Request.ApprovedAt,
            row.Request.Note);
    }

    private sealed record UnsafePluginRequestRow(
        UnsafePluginRequest Request,
        string RequestedByName,
        string? ApprovedByName);
}
