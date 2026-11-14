using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class GroupsEndpoints
{
    public static void MapGroupsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/groups")
            .RequireAuthorization(Mc609Defaults.PlatformAdminPolicy);

        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(GroupService groups, CancellationToken cancellationToken)
    {
        var items = await groups.ListAsync(cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> CreateAsync(
        CreateGroupRequest request,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        var error = Validation.ValidateGroupName(request.Name);
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [error] });
        }

        var group = await groups.CreateAsync(request.Name, request.Description, cancellationToken);
        return Results.Ok(ContractMapper.ToResponse(group));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateGroupRequest request,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        var error = Validation.ValidateGroupName(request.Name);
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [error] });
        }

        var group = await groups.UpdateAsync(id, request.Name, request.Description, cancellationToken);
        return Results.Ok(ContractMapper.ToResponse(group));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        await groups.DeleteAsync(id, cancellationToken);
        return Results.NoContent();
    }
}
