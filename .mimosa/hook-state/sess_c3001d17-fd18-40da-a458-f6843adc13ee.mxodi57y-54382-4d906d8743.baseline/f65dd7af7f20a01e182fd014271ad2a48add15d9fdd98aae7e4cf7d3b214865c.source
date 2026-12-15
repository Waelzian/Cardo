using Cardo.Observability.Contracts;

namespace Cardo.Observability.SecurityAudit;

/// <summary>身份审计源由 Host 实现：用服务令牌调用 IdP 内部审计 API，不透传浏览器令牌。</summary>
public interface IIdentityAuditSource
{
    Task<SecurityAuditPage> QueryAsync(
        SecurityAuditQuery query,
        CancellationToken cancellationToken);

    Task<SecurityAuditSourceStatus> ProbeAsync(CancellationToken cancellationToken);
}
