using Mc609.Management.Contracts;
using Mc609.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

/// <summary>未登录页面需要的最小信息：密码规则、注册开关、MFA 方式。</summary>
public static class PublicEndpoints
{
    public static void MapPublicEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public");

        group.MapGet("/security-policy", GetSecurityPolicyAsync);
    }

    private static async Task<IResult> GetSecurityPolicyAsync(
        PlatformSettingsStore store,
        CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);
        var security = snapshot.Security;

        return Results.Ok(new PublicSecurityPolicyResponse(
            security.Registration.SelfRegistrationEnabled,
            snapshot.Smtp.Enabled,
            security.Password.MinLength,
            security.Password.RequireLetter,
            security.Password.RequireDigit,
            security.Mfa.Policy,
            security.Mfa.TotpEnabled,
            security.Mfa.PasskeyEnabled));
    }
}
