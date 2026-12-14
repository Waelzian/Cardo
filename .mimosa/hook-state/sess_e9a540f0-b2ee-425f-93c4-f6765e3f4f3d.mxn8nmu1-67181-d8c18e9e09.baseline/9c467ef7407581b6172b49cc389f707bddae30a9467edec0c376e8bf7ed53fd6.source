using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>服务器代理入网端点；匿名访问，且只允许在 5443 代理端口访问。</summary>
public static class ServerAgentEnrollEndpoints
{
    public static void MapServerAgentEnrollEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/server-agent/v1/enroll", EnrollAsync).AllowAnonymous();
    }

    private static async Task<IResult> EnrollAsync(
        ServerEnrollmentRequest request,
        ServerEnrollmentService enrollment,
        CancellationToken cancellationToken)
        => Results.Ok(await enrollment.EnrollAsync(request, cancellationToken));
}
