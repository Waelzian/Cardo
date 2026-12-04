using Cardo.Identity.Contracts;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>未登录页面可读取的公开信息，只暴露与表单校验相关的策略摘要。</summary>
public static class PublicEndpoints
{
    public static void MapPublicEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/public/security-policy", GetSecurityPolicyAsync);
    }

    private static async Task<IResult> GetSecurityPolicyAsync(
        IdpSettingsStore settingsStore,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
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
