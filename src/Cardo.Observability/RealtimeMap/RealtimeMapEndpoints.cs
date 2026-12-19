using System.Text.Json;
using System.Threading.Channels;
using Cardo.Observability.RealtimeMap.Geo;
using Cardo.Observability.RealtimeMap.Traffic;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Observability.RealtimeMap;

/// <summary>实时大屏：SSE 流、状态、GeoIP 诊断与热重载。</summary>
public static class RealtimeMapEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void MapRealtimeMapEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/observability/realtime-map/stream", StreamAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));

        app.MapGet("/api/observability/realtime-map/status", GetStatus)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));

        app.MapPost("/api/observability/realtime-map/resolve", ResolveAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformAdmin));

        app.MapPost("/api/observability/realtime-map/reload", Reload)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformAdmin));
    }

    private static IResult GetStatus(RealtimeTrafficHub hub) => Results.Ok(hub.GetStatus());

    private static IResult Reload(GeoIpResolver resolver)
    {
        resolver.Load();
        return Results.Ok(resolver.GetStatus());
    }

    private static IResult ResolveAsync(ResolveGeoRequest request, GeoIpResolver resolver)
    {
        var ips = (request.Ips ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .Take(50)
            .ToList();

        if (ips.Count == 0)
        {
            throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                "invalid_request",
                "请提供至少一个 IP。");
        }

        return Results.Ok(new ResolveGeoResponse(
            ips.Select(ip => new ResolveGeoItem(ip, resolver.Resolve(ip))).ToList()));
    }

    private static async Task StreamAsync(
        HttpContext context,
        string? gatewayId,
        RealtimeTrafficHub hub,
        CancellationToken cancellationToken)
    {
        using var subscription = hub.Subscribe(gatewayId);

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers["X-Accel-Buffering"] = "no";
        await context.Response.Body.FlushAsync(cancellationToken);

        try
        {
            await foreach (var frame in subscription.Reader.ReadAllAsync(cancellationToken))
            {
                var json = JsonSerializer.Serialize(frame, JsonOptions);
                await context.Response.WriteAsync(
                    $"event: traffic_frame\ndata: {json}\n\n",
                    cancellationToken);
                await context.Response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // 浏览器关闭或页面隐藏后主动断开。
        }
        catch (IOException)
        {
            // 客户端在写入中途断开。
        }
    }
}
