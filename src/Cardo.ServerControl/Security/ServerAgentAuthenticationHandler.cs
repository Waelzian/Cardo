using System.Security.Claims;
using System.Text.Encodings.Web;
using Cardo.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Security;

/// <summary>从 mTLS 客户端证书识别服务器代理；证书链、序列号与服务器状态在服务层校验。</summary>
public sealed class ServerAgentAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ServerAgentCertificateService certificates)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var certificate = Context.Connection.ClientCertificate;

        if (certificate is null)
        {
            return AuthenticateResult.Fail("缺少服务器代理客户端证书。");
        }

        var identityInfo = await certificates.ValidateIdentityAsync(certificate, Context.RequestAborted);

        if (identityInfo is null)
        {
            return AuthenticateResult.Fail("服务器代理证书无效或已撤销。");
        }

        var claims = new[]
        {
            new Claim(CardoDefaults.ServerAgentIdClaim, identityInfo.ServerId.ToString()),
            new Claim(ClaimTypes.Name, identityInfo.Name),
        };

        var identity = new ClaimsIdentity(claims, CardoDefaults.ServerAgentScheme);
        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(
            new AuthenticationTicket(principal, CardoDefaults.ServerAgentScheme));
    }
}
