using Mc609.Gateway.Runtime;
using Mc609.Gateway.Stores;
using Microsoft.Extensions.Options;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// 把 pointer 指向的快照加载成 YARP 配置。保存路径提交后主动调用并等待应用确认；
/// 轮询服务只在版本变化时调用。加载失败保留旧配置，不服务半成品。
/// </summary>
public sealed class GatewayRuntimeReloader(
    GatewaySnapshotStore snapshots,
    GatewayConfigProvider provider,
    GatewayPolicyRegistry policies,
    GatewayConfigurationStatus status,
    IOptions<GatewayRuntimeOptions> options,
    ILogger<GatewayRuntimeReloader> logger)
{
    private long _lastAttemptedVersion = -1;
    private bool _lastLoadFailed;

    /// <summary>保存/重试：强制重放同一版本并等待 ConfigurationApplied。</summary>
    public async Task<GatewayApplyOutcome> ApplyAndWaitAsync(long version, CancellationToken cancellationToken)
    {
        status.Expect(version);

        if (status.AppliedVersion >= version && provider.Version == version && provider.HasLoaded)
        {
            return status.Snapshot();
        }

        try
        {
            var snapshot = await snapshots.ReadPublishedAsync(cancellationToken);
            if (snapshot is null)
            {
                ApplyEmpty();
            }
            else
            {
                LoadSnapshot(snapshot);
            }
        }
        catch (OperationCanceledException)
        {
            // 提交已完成后等待被取消（如客户端断开）：数据已持久化，
            // 返回 pending 交给轮询与手动重试收尾，不让 OCE 逸出成 500。
            return status.Snapshot();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "重新加载网关配置失败，版本 {Version}。", version);
            status.Expect(version);
            status.MarkFailed(version, ex.Message);
            return status.Snapshot();
        }

        return await status.WaitForAppliedAsync(version, options.Value.ApplyTimeout, cancellationToken);
    }

    /// <summary>启动与轮询：version 未变化时不重复触发 YARP 重载。</summary>
    public async Task ReloadIfChangedAsync(CancellationToken cancellationToken)
    {
        var snapshot = await snapshots.ReadPublishedAsync(cancellationToken);
        if (snapshot is null)
        {
            status.Expect(0);
            if (provider.Version != 0 || !provider.HasLoaded)
            {
                ApplyEmpty();
            }

            status.MarkApplied(0);
            return;
        }

        if (provider.HasLoaded && provider.Version == snapshot.Version)
        {
            status.Expect(snapshot.Version);
            return;
        }

        // 同一坏版本不无限自动重试；需要手动 POST /apply 或保存新版本。
        if (_lastLoadFailed && _lastAttemptedVersion == snapshot.Version)
        {
            status.Expect(snapshot.Version);
            return;
        }

        try
        {
            LoadSnapshot(snapshot);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _lastAttemptedVersion = snapshot.Version;
            _lastLoadFailed = true;
            logger.LogError(ex, "加载网关快照版本 {Version} 失败，保留旧配置。", snapshot.Version);
            status.Expect(snapshot.Version);
            status.MarkFailed(snapshot.Version, ex.Message);
        }
    }

    private void LoadSnapshot(PublishedGatewaySnapshot snapshot)
    {
        if (snapshot.SchemaVersion > GatewaySnapshotDocument.CurrentSchemaVersion)
        {
            throw new InvalidOperationException(
                $"快照 schema 版本 {snapshot.SchemaVersion} 高于当前支持的 {GatewaySnapshotDocument.CurrentSchemaVersion}。");
        }

        var document = GatewaySnapshotJson.Deserialize(snapshot.Payload);
        var registry = document.Policies.ToDictionary(
            pair => pair.Key,
            pair => GatewayRoutePolicy.FromSnapshot(pair.Value),
            StringComparer.Ordinal);

        var reservedKeyDrops = new List<string>();
        var routeConfigs = GatewaySnapshotConfigBuilder.BuildRoutes(document, reservedKeyDrops);
        var clusterConfigs = GatewaySnapshotConfigBuilder.BuildClusters(document, reservedKeyDrops);
        if (reservedKeyDrops.Count > 0)
        {
            logger.LogWarning(
                "快照版本 {Version} 的 metadata 含保留前缀键，已在加载时剥离：{Keys}。",
                snapshot.Version,
                string.Join(", ", reservedKeyDrops));
        }

        // 先更新 registry 再交给 YARP，避免新端点构建时查不到策略。
        policies.Update(registry);
        status.Expect(snapshot.Version);
        _lastAttemptedVersion = snapshot.Version;
        _lastLoadFailed = false;
        provider.Update(new GatewayProxyConfig(snapshot.Version, routeConfigs, clusterConfigs));

        logger.LogInformation(
            "已加载网关快照版本 {Version}：{RouteCount} 条路由、{ClusterCount} 个集群。",
            snapshot.Version,
            routeConfigs.Count,
            clusterConfigs.Count);
    }

    private void ApplyEmpty()
    {
        policies.Update(new Dictionary<string, GatewayRoutePolicy>(StringComparer.Ordinal));
        provider.Update(GatewayProxyConfig.Empty());
    }
}
