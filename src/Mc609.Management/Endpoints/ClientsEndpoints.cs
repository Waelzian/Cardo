using System.Security.Claims;
using Mc609.IdP.Models;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class ClientsEndpoints
{
    public static void MapClientsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/clients");

        group.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ClientsRead));
        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ClientsRead));
        group.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ClientsWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ClientsWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ClientsWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/secrets", CreateSecretAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ClientsWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}/secrets/{secretId:guid}", RevokeSecretAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ClientsWrite))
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
        var currentPage = page ?? 1;
        var currentSize = pageSize ?? 20;
        var result = await clients.ListAsync(
            search,
            type,
            enabled,
            currentPage,
            currentSize,
            cancellationToken);

        return Results.Ok(new ClientListResponse(
            result.Items.Select(ContractMapper.ToResponse).ToList(),
            result.Total,
            currentPage,
            currentSize));
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        ClientAdminService clients,
        CancellationToken cancellationToken)
        => Results.Ok(ContractMapper.ToResponse(await clients.GetAsync(id, cancellationToken)));

    private static async Task<IResult> CreateAsync(
        CreateClientRequest request,
        ClientAdminService clients,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var input = new CreateClientInput(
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
            request.RefreshTokenLifetimeDays);

        var result = await clients.CreateAsync(
            input,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(new CreateClientResponse(
            ContractMapper.ToResponse(result.Client),
            result.ClientSecret));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateClientRequest request,
        ClientAdminService clients,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var input = new UpdateClientInput(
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
            request.RefreshTokenLifetimeDays);

        var detail = await clients.UpdateAsync(
            id,
            input,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ClientAdminService clients,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await clients.DeleteAsync(
            id,
            principal.GetUserId() ?? Guid.Empty,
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
            principal.GetUserId() ?? Guid.Empty,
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
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }
}
