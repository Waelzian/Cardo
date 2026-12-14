using System.Security.Claims;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>OIDC 签名密钥列表与轮换。</summary>
public static class SigningKeysAdminEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.SigningKeysRead);
    private static readonly string Rotate = PermissionPolicies.For(CardoPermissions.SigningKeysRotate);

    public static void MapSigningKeysAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity/signing-keys");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapPost("/rotate", RotateAsync)
            .RequireAuthorization(Rotate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        SigningKeyAdminService keys,
        CancellationToken cancellationToken)
        => Results.Ok((await keys.ListAsync(cancellationToken))
            .Select(OidcAdminContractMapper.ToResponse)
            .ToList());

    private static async Task<IResult> RotateAsync(
        SigningKeyAdminService keys,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var key = await keys.RotateAsync(
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(OidcAdminContractMapper.ToResponse(key));
    }
}
