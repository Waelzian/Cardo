using System.Text.Json.Serialization;
using Cardo.Identity.Services;
using Cardo.Identity.Settings;
using Cardo.Identity.Stores;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Endpoints;

/// <summary>CLI 直接改库或跨进程变更后主动失效进程内认证状态缓存。</summary>
public sealed record AuthStateInvalidateRequest(
    [property: JsonPropertyName("scope")] string? Scope,
    [property: JsonPropertyName("user_id")] Guid? UserId,
    [property: JsonPropertyName("client_id")] string? ClientId);

public static class InternalAuthStateEndpoints
{
    public static void MapInternalAuthStateEndpoints(this IEndpointRouteBuilder app)
        => app.MapPost("/api/internal/auth-state/invalidate", HandleAsync);

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        IOptions<IdpOptions> options,
        PermissionSnapshotCache permissions,
        ClientAuthCache clients,
        IdpSettingsStore settings,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        var request = await context.Request.ReadFromJsonAsync<AuthStateInvalidateRequest>(
            cancellationToken);

        var scope = request?.Scope?.Trim().ToLowerInvariant();
        switch (scope)
        {
            case "all":
                permissions.InvalidateAll();
                clients.InvalidateAll();
                settings.Invalidate();
                break;
            case "user":
                if (request?.UserId is null)
                {
                    return Results.BadRequest(new { code = "user_id_required", message = "缺少 user_id。" });
                }

                permissions.InvalidateUser(request.UserId.Value);
                break;
            case "settings":
                settings.Invalidate();
                break;
            case "client":
                if (string.IsNullOrWhiteSpace(request?.ClientId))
                {
                    clients.InvalidateAll();
                }
                else
                {
                    clients.Invalidate(request.ClientId);
                }

                break;
            default:
                return Results.BadRequest(new { code = "invalid_scope", message = "scope 必须是 all、user、settings 或 client。" });
        }

        return Results.Ok(new { invalidated = scope });
    }
}
