using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Host.PanelAuth;

/// <summary>控制面初始化向导入口。匿名可用，但只接受回环/内网来源。</summary>
public static class ControlSetupEndpoints
{
    public static void MapControlSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/setup");

        group.MapGet("/status", GetStatusAsync);
        group.MapPost("/complete", CompleteAsync);
    }

    private static async Task<IResult> GetStatusAsync(
        HttpContext context,
        ControlSetupService setup,
        CancellationToken cancellationToken)
    {
        if (!NetworkAddresses.IsPrivateOrLoopback(context.Connection.RemoteIpAddress))
        {
            return PrivateOnly();
        }

        return Results.Ok(await setup.GetStatusAsync(
            includeDiagnostics: true,
            context.Request,
            cancellationToken));
    }

    private static async Task<IResult> CompleteAsync(
        ControlSetupCompleteRequest request,
        HttpContext context,
        ControlSetupService setup,
        CancellationToken cancellationToken)
    {
        if (!NetworkAddresses.IsPrivateOrLoopback(context.Connection.RemoteIpAddress))
        {
            return PrivateOnly();
        }

        try
        {
            var response = await setup.CompleteAsync(
                request,
                context.Request,
                context.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);

            return Results.Ok(response);
        }
        catch (SetupValidationException ex)
        {
            return Results.ValidationProblem(ex.Errors);
        }
    }

    private static IResult PrivateOnly()
        => Results.Json(
            new { code = "setup_restricted", message = "初始化只允许本机或内网来源。" },
            statusCode: StatusCodes.Status403Forbidden);
}
