using Cardo.Observability.Contracts;

namespace Cardo.Observability.GatewayLogs;

/// <summary>网关审计日志只读查询抽象；支持切换 observe-gateway (VictoriaLogs) 与 ClickHouse。</summary>
public interface IGatewayLogStore
{
    bool Enabled { get; }

    Task<SecurityAuditPage> QueryAsync(GatewayLogQuery query, CancellationToken cancellationToken);

    Task<SecurityAuditSourceStatus> ProbeAsync(CancellationToken cancellationToken);
}
