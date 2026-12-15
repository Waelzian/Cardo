using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>OIDC 客户端、密钥与允许范围管理。</summary>
public static class ClientsAdminEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ClientsRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.ClientsWrite);

    public static void MapClientsAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity/clients");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/secrets", CreateSecretAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}/secrets/{secretId:guid}", RevokeSecretAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        string? search,
        string? type,
        bool? enabled,
        int? page,
        int? pageSize,
        ClientAdminService clients,
        CancellationToken cancellationToken)
    {
        var pageNumber = Math.Max(page ?? 1, 1);
        var size = Math.Clamp(pageSize ?? 20, 1, 100);

        var result = await clients.ListAsync(
            search,
            type,
            enabled,
            pageNumber,
            size,
            cancellationToken);

        return Results.Ok(new ClientListResponse(
            result.Items.Select(OidcAdminContractMapper.ToResponse).ToList(),
            result.Total,
            pageNumber,
            size));
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        ClientAdminService clients,
        CancellationToken cancellationToken)
        => Results.Ok(OidcAdminContractMapper.ToResponse(
            await clients.GetAsync(id, cancellationToken)));

    private static async Task<IResult> CreateAsync(
        CreateClientRequest request,
        ClientAdminService clients,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var result = await clients.CreateAsync(
            new CreateClientInput(
                request.ClientId,
                request.DisplayName,
                request.Description,
                request.Type,
                request.Enabled,
                request.ConsentMode,
                request.AllowOfflineAccess,
                request.RedirectUris ?? [],
                request.PostLogoutRedirectUris ?? [],
                request.AllowedResourceIds ?? [],
                request.AllowedScopeIds ?? [],
                request.AccessTokenLifetimeSeconds,
                request.IdTokenLifetimeSeconds,
                request.RefreshTokenLifetimeDays),
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(new CreateClientResponse(
            OidcAdminContractMapper.ToResponse(result.Client),
            result.ClientSecret));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateClientRequest request,
        ClientAdminService clients,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var client = await clients.UpdateAsync(
            id,
            new UpdateClientInput(
                request.DisplayName,
                request.Description,
                request.Enabled,
                request.ConsentMode,
                request.AllowOfflineAccess,
                request.RedirectUris ?? [],
                request.PostLogoutRedirectUris ?? [],
                request.AllowedResourceIds ?? [],
                request.AllowedScopeIds ?? [],
                request.AccessTokenLifetimeSeconds,
                request.IdTokenLifetimeSeconds,
                request.RefreshTokenLifetimeDays),
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(OidcAdminContractMapper.ToResponse(client));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ClientAdminService clients,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await clients.DeleteAsync(
            id,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> CreateSecretAsync(
        Guid id,
        ClientAdminService clients,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var secret = await clients.CreateSecretAsync(
            id,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(new CreateClientSecretResponse(
            secret.Id,
            secret.Hint,
            secret.Plaintext,
            secret.CreatedAt));
    }

    private static async Task<IResult> RevokeSecretAsync(
        Guid id,
        Guid secretId,
        ClientAdminService clients,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await clients.RevokeSecretAsync(
            id,
            secretId,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }
}
