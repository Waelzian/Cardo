using Cardo.Identity.Contracts;
using Cardo.Identity.Infrastructure;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>初始化向导。初始化完成后除 status 外一律 404，避免匿名写入口长期开放。</summary>
public static class SetupEndpoints
{
    public static void MapSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/setup");

        group.MapGet("/status", GetStatusAsync);
        group.MapPost("/test-database", TestDatabaseAsync);
        group.MapPost("/test-email", TestEmailAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.SetupTestEmail);
        group.MapPost("/complete", CompleteAsync);
    }

    private static async Task<IResult> GetStatusAsync(
        HttpContext context,
        SetupService setup,
        CancellationToken cancellationToken)
        => Results.Ok(await setup.GetStatusAsync(
            NetworkAddresses.IsPrivateOrLoopback(context.Connection.RemoteIpAddress),
            cancellationToken));

    private static async Task<IResult> TestDatabaseAsync(
        HttpContext context,
        SetupService setup,
        CancellationToken cancellationToken)
    {
        if (await setup.IsInitializedAsync(cancellationToken))
        {
            return Results.NotFound();
        }

        if (!NetworkAddresses.IsPrivateOrLoopback(context.Connection.RemoteIpAddress))
        {
            return PrivateOnly();
        }

        return Results.Ok(await setup.TestDatabaseAsync(cancellationToken));
    }

    private static async Task<IResult> TestEmailAsync(
        SetupTestEmailRequest request,
        HttpContext context,
        SetupService setup,
        CancellationToken cancellationToken)
    {
        if (await setup.IsInitializedAsync(cancellationToken))
        {
            return Results.NotFound();
        }

        // 匿名邮件测试只允许本机/内网发起，且目标 SMTP 也必须是回环或内网，
        // 避免被当作任意 SMTP 探测/中继。
        if (!NetworkAddresses.IsPrivateOrLoopback(context.Connection.RemoteIpAddress))
        {
            return PrivateOnly();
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
        CompleteSetupRequest request,
        SetupService setup,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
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
                "平台已完成初始化。");
        }

        try
        {
            var response = await setup.CompleteAsync(
                request,
                httpContext.Connection.RemoteIpAddress?.ToString(),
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

    private static IResult PrivateOnly()
        => Results.Json(
            new { code = "setup_restricted", message = "初始化诊断仅限本机或内网来源。" },
            statusCode: StatusCodes.Status403Forbidden);
}
