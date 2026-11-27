using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署级插件目录覆盖：启用/禁用、展示名、分类、位置、UI 提示、追加加密字段与信任标记。
/// 覆盖不能移除安全字段，也不能突破系统生成/拒绝清单等硬规则。
/// </summary>
public sealed class PluginOverrideService(
    CardoDbContext db,
    DeploymentService deployments,
    PluginPolicyService pluginPolicies,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PluginOverrideListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var rows = await db.GatewayPluginOverrides
            .Where(x => x.DeploymentId == deploymentId)
            .OrderBy(x => x.PluginName)
            .ToListAsync(cancellationToken);

        return new PluginOverrideListResponse(
            deploymentId,
            rows.Select(ToResponse).ToList());
    }

    public async Task<PluginOverrideResponse> UpsertAsync(
        Guid deploymentId,
        string pluginName,
        PluginOverrideUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var name = (pluginName ?? string.Empty).Trim();
        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);

        if (policy.Find(name) is null)
        {
            throw BusinessErrorException.NotFound($"插件 {name} 的目录项");
        }

        var positions = NormalizePositions(name, request.Positions);
        var uiSchema = ParseJsonObject(request.UiSchema, "uiSchema");
        var encryptFields = (request.EncryptFields ?? [])
            .Select(x => x?.Trim() ?? string.Empty)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (encryptFields.Any(x => x.Length > 200))
        {
            throw BusinessErrorException.Invalid("invalid_encrypt_field", "加密字段路径最长 200 个字符。");
        }

        var row = await db.GatewayPluginOverrides
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.PluginName == name,
                cancellationToken);

        if (row is null)
        {
            row = new GatewayPluginOverride
            {
                DeploymentId = deploymentId,
                PluginName = name,
            };
            db.GatewayPluginOverrides.Add(row);
        }
        else
        {
            RowVersion.Apply(db, row, request.Version);
        }

        row.Enabled = request.Enabled;
        row.DisplayName = GatewayValidation.OptionalText(request.DisplayName, 100, "插件显示名");
        row.Category = GatewayValidation.OptionalText(request.Category, 50, "插件分类");
        row.Positions = positions;
        row.UiSchema = uiSchema?.ToJsonString();
        row.EncryptFields = encryptFields;
        row.Trusted = request.Trusted;
        row.Notes = GatewayValidation.OptionalText(request.Notes, 1000, "插件备注");
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedBy = actor.Id;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }

        await audit.WriteAsync(
            "gateway.plugin_override.updated",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new
            {
                plugin = name,
                enabled = row.Enabled,
                trusted = row.Trusted,
                positions = row.Positions,
            }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(row);
    }

    public async Task<PluginOverrideResponse> SetEnabledAsync(
        Guid deploymentId,
        string pluginName,
        bool enabled,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);

        if (policy.Find(pluginName) is null)
        {
            throw BusinessErrorException.NotFound($"插件 {pluginName} 的目录项");
        }

        var row = await db.GatewayPluginOverrides
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.PluginName == pluginName,
                cancellationToken);

        if (row is null)
        {
            row = new GatewayPluginOverride
            {
                DeploymentId = deploymentId,
                PluginName = pluginName,
            };
            db.GatewayPluginOverrides.Add(row);
        }

        row.Enabled = enabled;
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedBy = actor.Id;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_override.updated",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { plugin = pluginName, enabled }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(row);
    }

    public async Task DeleteAsync(
        Guid deploymentId,
        string pluginName,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var row = await db.GatewayPluginOverrides
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.PluginName == pluginName,
                cancellationToken);

        if (row is null)
        {
            return;
        }

        db.GatewayPluginOverrides.Remove(row);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_override.deleted",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { plugin = pluginName }),
            actor.IpAddress,
            cancellationToken);
    }

    private static List<string>? NormalizePositions(string name, IReadOnlyList<string>? positions)
    {
        if (positions is null)
        {
            return null;
        }

        var result = positions
            .Select(x => x?.Trim().ToLowerInvariant() ?? string.Empty)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (result.Count == 0)
        {
            return null;
        }

        if (result.Any(x => x is not (
                PluginPositions.Route or PluginPositions.Global
                or PluginPositions.ConsumerGroup or PluginPositions.Stream)))
        {
            throw BusinessErrorException.Invalid(
                "invalid_plugin_position",
                "位置只能是 route、global、consumer_group 或 stream。");
        }

        if (name == "cors" && result.Contains(PluginPositions.Global))
        {
            throw BusinessErrorException.Invalid("invalid_plugin_position", "插件 cors 不能挂在全局。");
        }

        if (PluginSupport.IsSystemGenerated(name)
            && result.Any(x => x != PluginPositions.Route))
        {
            throw BusinessErrorException.Invalid(
                "invalid_plugin_position",
                $"系统生成插件 {name} 只允许路由位置。");
        }

        return result;
    }

    private static JsonObject? ParseJsonObject(string? json, string label)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject
                   ?? throw BusinessErrorException.Invalid(
                       $"invalid_{label}",
                       $"{label} 必须是 JSON 对象。");
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid($"invalid_{label}", $"{label} 不是合法 JSON。");
        }
    }

    private PluginOverrideResponse ToResponse(GatewayPluginOverride row)
        => new(
            row.PluginName,
            row.Enabled,
            row.DisplayName,
            row.Category,
            row.Positions,
            row.UiSchema,
            row.EncryptFields,
            row.Trusted,
            row.Notes,
            row.UpdatedAt,
            RowVersion.Read(db, row));
}
