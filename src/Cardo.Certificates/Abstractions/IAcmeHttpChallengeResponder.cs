namespace Cardo.Certificates.Abstractions;

/// <summary>
/// ACME HTTP-01 应答器边界：Certificates 不直接依赖 GatewayControl，
/// 由网关控制面注册实现，通过 APISIX 临时路由响应 <c>/.well-known/acme-challenge/{token}</c>。
/// </summary>
public interface IAcmeHttpChallengeResponder
{
    Task TestAsync(Guid? deploymentId, CancellationToken cancellationToken);

    Task<string> PresentAsync(
        Guid? deploymentId,
        string domain,
        string token,
        string keyAuthorization,
        CancellationToken cancellationToken);

    Task CleanupAsync(
        Guid? deploymentId,
        string domain,
        string token,
        CancellationToken cancellationToken);
}
