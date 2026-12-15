using System.Security.Claims;
using System.Text.Encodings.Web;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Security;

/// <summary>从 mTLS 客户端证书识别网关代理；证书链、序列号与撤销状态在服务层校验。</summary>
public sealed class AgentCertificateAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    GatewayAgentCertificateService certificates)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var certificate = Context.Connection.ClientCertificate;

        if (certificate is null)
        {
            return AuthenticateResult.Fail("缺少代理客户端证书。");
        }

        var agent = await certificates.ValidateAsync(certificate, Context.RequestAborted);

        if (agent is null)
        {
            return AuthenticateResult.Fail("代理证书无效或已撤销。");
        }

        var claims = new[]
        {
            new Claim(CardoDefaults.AgentIdClaim, agent.Id.ToString()),
            new Claim(CardoDefaults.AgentDeploymentClaim, agent.DeploymentId.ToString()),
            new Claim(ClaimTypes.Name, agent.Name),
        };

        var identity = new ClaimsIdentity(claims, CardoDefaults.AgentScheme);
        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, CardoDefaults.AgentScheme));
    }
}
