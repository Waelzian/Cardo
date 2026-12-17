using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>命令模板库：列表全员可读，写操作由运维权限与 MFA 保护。</summary>
public static class ServerTemplateEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ServersRead);
    private static readonly string Operate = PermissionPolicies.For(CardoPermissions.ServersOperate);

    public static void MapServerTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var templates = app.MapGroup("/api/servers/command-templates");

        templates.MapGet(string.Empty, ListAsync).RequireAuthorization(Read);
        templates.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        templates.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        templates.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        ServerCommandTemplateService templates,
        CancellationToken cancellationToken)
        => Results.Ok(await templates.ListAsync(cancellationToken));

    private static async Task<IResult> CreateAsync(
        SaveServerCommandTemplateRequest request,
        HttpContext context,
        ServerCommandTemplateService templates,
        CancellationToken cancellationToken)
        => Results.Ok(await templates.CreateAsync(
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        SaveServerCommandTemplateRequest request,
        HttpContext context,
        ServerCommandTemplateService templates,
        CancellationToken cancellationToken)
        => Results.Ok(await templates.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        ServerCommandTemplateService templates,
        CancellationToken cancellationToken)
    {
        await templates.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
