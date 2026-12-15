using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;

namespace Cardo.GatewayControl.Services;

/// <summary>原生资源变更的审计事件；只记录类型、ID 与启用状态，不写正文。</summary>
public static class NativeResourceAudit
{
    public static Task WriteAsync(
        AuditEventWriter audit,
        string action,
        Guid deploymentId,
        GatewayNativeResource resource,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new
            {
                kind = resource.Kind,
                resourceId = resource.ResourceId,
                enabled = resource.Enabled,
            }),
            actor.IpAddress,
            cancellationToken);
}
