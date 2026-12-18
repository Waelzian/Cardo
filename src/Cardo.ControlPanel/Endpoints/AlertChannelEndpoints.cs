using System.Security.Claims;
using Cardo.ControlPanel.Contracts;
using Cardo.ControlPanel.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ControlPanel.Endpoints;

/// <summary>告警多渠道通知目标管理与测试发送接口。</summary>
public static class AlertChannelEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.PlatformSettingsRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.PlatformSettingsWrite);

    public static void MapAlertChannelEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/control/settings/alert-channels");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/test", TestAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        AlertChannelService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(cancellationToken));

    private static async Task<IResult> CreateAsync(
        CreateAlertChannelRequest request,
        AlertChannelService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalid(AlertChannelService.ValidateCreate(request));

        var created = await service.CreateAsync(
            request,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return Results.Created($"/api/control/settings/alert-channels/{created.Id}", created);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateAlertChannelRequest request,
        AlertChannelService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalid(AlertChannelService.ValidateUpdate(request));

        var updated = await service.UpdateAsync(
            id,
            request,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return Results.Ok(updated);
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        AlertChannelService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        await service.DeleteAsync(
            id,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> TestAsync(
        Guid id,
        AlertChannelService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.TestAsync(id, cancellationToken));

    private static Guid? ActorId(ClaimsPrincipal principal)
        => Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static void ThrowIfInvalid(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                ApiErrorCodes.ValidationFailed,
                "请求参数校验失败。",
                errors);
        }
    }
}
