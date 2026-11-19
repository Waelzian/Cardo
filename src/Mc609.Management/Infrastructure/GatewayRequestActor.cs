using System.Security.Claims;
using Mc609.Gateway.Models;
using Microsoft.AspNetCore.Http;

namespace Mc609.Management.Infrastructure;

public static class GatewayRequestActor
{
    public static GatewayActor From(ClaimsPrincipal principal, HttpContext context)
        => new(principal.GetUserId(), principal.Identity?.Name, context.GetClientIp());
}
