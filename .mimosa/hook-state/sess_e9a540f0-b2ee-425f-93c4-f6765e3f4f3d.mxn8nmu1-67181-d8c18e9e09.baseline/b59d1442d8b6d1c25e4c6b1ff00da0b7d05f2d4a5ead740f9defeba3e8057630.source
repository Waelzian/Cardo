using System.Security.Cryptography;
using System.Text;
using Cardo.Identity.Contracts;
using Cardo.Identity.Infrastructure;
using Cardo.Identity.Services;
using Cardo.Platform;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Endpoints;

/// <summary>
/// IdP 内部初始化接口：只允许回环/内网 + 服务令牌，由 Control Plane 的初始化向导调用。
/// 公网初始化入口在 Control Plane；IdP 不暴露匿名写入口。
/// </summary>
public static class InternalSetupEndpoints
{
    public static void MapInternalSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/internal/setup");

        group.MapGet("/status", GetStatusAsync);
        group.MapPost("/test-database", TestDatabaseAsync);
        group.MapPost("/test-email", TestEmailAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.SetupTestEmail);
        group.MapPost("/complete", CompleteAsync);
    }

    private static async Task<IResult> GetStatusAsync(
        HttpContext context,
        IOptions<IdpOptions> options,
        IdpSetupService setup,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        return Results.Ok(await setup.GetStatusAsync(includeDiagnostics: true, cancellationToken));
    }

    private static async Task<IResult> TestDatabaseAsync(
        HttpContext context,
        IOptions<IdpOptions> options,
        IdpSetupService setup,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        if (await setup.IsInitializedAsync(cancellationToken))
        {
            return Results.NotFound();
        }

        return Results.Ok(await setup.TestDatabaseAsync(cancellationToken));
    }

    private static async Task<IResult> TestEmailAsync(
        SetupTestEmailRequest request,
        HttpContext context,
        IOptions<IdpOptions> options,
        IdpSetupService setup,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        if (await setup.IsInitializedAsync(cancellationToken))
        {
            return Results.NotFound();
        }

        if (!await NetworkAddresses.IsPrivateOrLoopbackHostAsync(
                request.Smtp.Host ?? string.Empty,
                cancellationToken))
        {
            return Validation("smtp.host", "仅允许回环或内网 SMTP 主机。");
        }

        var emailError = IdentityValidation.ValidateOptionalEmail(request.To);
        if (emailError is not null)
        {
            return Validation("to", emailError);
        }

        var smtpError = IdentityValidation.ValidateSmtpInput(request.Smtp);
        if (smtpError is not null)
        {
            return Validation("smtp.host", smtpError);
        }

        return Results.Ok(await setup.TestEmailAsync(request.Smtp, request.To, cancellationToken));
    }

    private static async Task<IResult> CompleteAsync(
        IdpSetupCompleteRequest request,
        HttpContext context,
        IOptions<IdpOptions> options,
        IdpSetupService setup,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        var errors = IdentityValidation.ValidateSetup(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        if (await setup.IsInitializedAsync(cancellationToken))
        {
            return LoginResultMapper.Error(
                StatusCodes.Status409Conflict,
                "already_initialized",
                "身份服务已完成初始化。");
        }

        try
        {
            var response = await setup.CompleteAsync(
                request,
                context.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);

            return Results.Ok(response);
        }
        catch (SetupValidationException ex)
        {
            return Results.ValidationProblem(ex.Errors);
        }
    }

    private static IResult Validation(string field, string message)
        => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
