using Cardo.Observability.Contracts;
using Cardo.Observability.Infrastructure;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.GatewayLogs;

/// <summary>按 Observability:LogStore:Provider 在 VictoriaLogs (observer) 与 ClickHouse 间路由网关日志查询。</summary>
public sealed class GatewayLogStoreRouter(
    ObserverGatewayLogStore observer,
    ClickHouseLogStore clickHouse,
    IOptions<GatewayLogStoreOptions> options) : IGatewayLogStore
{
    private readonly GatewayLogStoreOptions _options = options.Value;

    public bool Enabled => _options.Enabled;

    public Task<SecurityAuditPage> QueryAsync(GatewayLogQuery query, CancellationToken cancellationToken)
        => Select().QueryAsync(query, cancellationToken);

    public Task<SecurityAuditSourceStatus> ProbeAsync(CancellationToken cancellationToken)
        => Select().ProbeAsync(cancellationToken);

    private IGatewayLogStore Select()
        => string.Equals(_options.Provider, "clickhouse", StringComparison.OrdinalIgnoreCase)
            ? clickHouse
            : observer;
}
