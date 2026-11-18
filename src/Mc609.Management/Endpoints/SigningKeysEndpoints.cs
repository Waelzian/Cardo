using System.Security.Claims;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class SigningKeysEndpoints
{
    public static void MapSigningKeysEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/signing-keys");

        group.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.SigningKeysRead));
        group.MapPost("/rotate", RotateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.SigningKeysRotate))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        SigningKeyAdminService keys,
        CancellationToken cancellationToken)
    {
        var items = await keys.ListAsync(cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> RotateAsync(
        SigningKeyAdminService keys,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var key = await keys.RotateAsync(
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(key));
    }
}
