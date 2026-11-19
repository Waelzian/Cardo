using System.Text.Json;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;
using Mc609.Gateway.Stores;
using Mc609.Platform;

namespace Mc609.Gateway.Services;

/// <summary>配置应用状态与手动重试。重试只重放当前 pointer 版本，不写管理数据、不产生快照。</summary>
public sealed class GatewayConfigApplyService(
    GatewayConfigurationStatus status,
    GatewayRuntimeReloader reloader,
    GatewayPublishedPointerStore pointer,
    AuditLogWriter audit)
{
    public GatewayApplyOutcome GetStatus() => status.Snapshot();

    public async Task<GatewayApplyOutcome> RetryAsync(
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        var version = await pointer.ReadVersionAsync(cancellationToken);
        var outcome = await reloader.ApplyAndWaitAsync(version, cancellationToken);

        await audit.WriteAsync(
            "gateway.config.apply_retried",
            actor.Id,
            actor.Name,
            "gateway_config",
            version.ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(new { outcome.Status, outcome.Error }),
            actor.Ip,
            cancellationToken);

        return outcome;
    }
}
