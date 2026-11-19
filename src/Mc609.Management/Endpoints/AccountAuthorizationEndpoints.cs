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

/// <summary>门户的已授权客户端：只允许浏览器会话管理本人授权。</summary>
public static class AccountAuthorizationEndpoints
{
    public static void MapAccountAuthorizationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/account/authorizations")
            .RequireAuthorization(Mc609Defaults.AccountSessionPolicy);

        group.MapGet("", ListAsync);
        group.MapDelete("/{clientId:guid}", RevokeAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        group.MapDelete("/{clientId:guid}/offline-access", RevokeOfflineAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal principal,
        UserService users,
        AccountAuthorizationService authorizations,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var rows = await authorizations.ListAsync(user.Id, cancellationToken);
        return Results.Ok(rows.Select(ToResponse).ToList());
    }

    private static async Task<IResult> RevokeAsync(
        Guid clientId,
        ClaimsPrincipal principal,
        UserService users,
        AccountAuthorizationService authorizations,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await authorizations.RevokeAsync(user, clientId, httpContext.GetClientIp(), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeOfflineAsync(
        Guid clientId,
        string? resource,
        ClaimsPrincipal principal,
        UserService users,
        AccountAuthorizationService authorizations,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await authorizations.RevokeOfflineAccessAsync(
            user,
            clientId,
            resource,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.NoContent();
    }

    private static AuthorizationClientResponse ToResponse(AccountAuthorizationSummary summary)
        => new(
            summary.ClientId,
            summary.ClientKey,
            summary.DisplayName,
            summary.ResourceId,
            summary.ResourceIdentifier,
            summary.ResourceDisplayName,
            summary.Preauthorized,
            summary.GrantedAt,
            summary.Scopes
                .Select(scope => new AuthorizedScopeResponse(
                    scope.Name,
                    scope.DisplayName,
                    scope.Source,
                    scope.Name == Mc609Scopes.OfflineAccess,
                    scope.Source == Mc609.Data.Entities.OidcConsentSources.User,
                    scope.GrantedAt))
                .ToList());
}
