using System.Text;
using System.Text.Json;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>部署备份导出与恢复到新部署；两者都要求写权限 + MFA。</summary>
public static class BackupEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void MapBackupEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/backup", ExportAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapPost("/api/gateway/environments/{environmentId:guid}/deployments/restore", RestoreAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ExportAsync(
        Guid deploymentId,
        HttpContext context,
        DeploymentBackupService backups,
        AuditEventWriter audit,
        Cardo.Shared.Abstractions.IClock clock,
        CancellationToken cancellationToken)
    {
        var document = await backups.ExportAsync(deploymentId, cancellationToken);
        var actor = ActorContext.From(context);
        var bytes = Encoding.UTF8.GetBytes(document.ToJsonString(JsonOptions));
        var fileName = $"cardo-backup-{deploymentId:N}-{clock.UtcNow:yyyyMMdd}.json";

        await audit.WriteAsync(
            "gateway.deployment.backup.exported",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            System.Text.Json.JsonSerializer.Serialize(new
            {
                checksum = document["checksum"]?.GetValue<string>(),
                bytes = bytes.Length,
            }),
            actor.IpAddress,
            cancellationToken);

        return Results.File(bytes, "application/json", fileName);
    }

    private static async Task<IResult> RestoreAsync(
        Guid environmentId,
        RestoreDeploymentRequest request,
        HttpContext context,
        DeploymentRestoreService restores,
        CancellationToken cancellationToken)
    {
        var actor = ActorContext.From(context);

        if (request.DryRun)
        {
            return Results.Ok(await restores.PreviewAsync(environmentId, request, cancellationToken));
        }

        return Results.Ok(await restores.RestoreAsync(environmentId, request, actor, cancellationToken));
    }
}
