using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Errors;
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
        group.MapPost("/test-database", TestDatabaseAsync);
        group.MapPost("/complete", CompleteAsync);
    }

    /// <summary>初始化第一步的连通性探测；只读，不创建或迁移任何结构。</summary>
    private static async Task<IResult> TestDatabaseAsync(
        HttpContext context,
        DatabaseProbe probe,
        CancellationToken cancellationToken)
    {
        if (!NetworkAddresses.IsPrivateOrLoopback(context.Connection.RemoteIpAddress))
        {
            return PrivateOnly(context);
        }

        var (success, version, error) = await probe.TestAsync(cancellationToken);

        return Results.Ok(new
        {
            success,
            serverVersion = version,
            error = success ? null : error ?? "数据库连接失败。",
        });
    }

    private static async Task<IResult> GetStatusAsync(
        HttpContext context,
        ControlSetupService setup,
        CancellationToken cancellationToken)
    {
        if (!NetworkAddresses.IsPrivateOrLoopback(context.Connection.RemoteIpAddress))
        {
            return PrivateOnly(context);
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
            return PrivateOnly(context);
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
            throw new BusinessErrorException(
                400,
                ApiErrorCodes.ValidationFailed,
                "请求参数校验失败。",
                ex.Errors);
        }
    }

    private static IResult PrivateOnly(HttpContext context)
        => Results.Json(
            new ApiErrorResponse(
                "setup_restricted",
                "初始化只允许本机或内网来源。",
                null,
                null,
                RequestTrace.GetOrCreate(context)),
            statusCode: StatusCodes.Status403Forbidden);
}
