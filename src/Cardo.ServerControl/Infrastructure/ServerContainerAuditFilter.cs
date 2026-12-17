using System.Text.Json;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Infrastructure;

/// <summary>
/// 容器工作台写操作的审计过滤器：记录动作、目标与结果状态。
/// 审计失败不阻断请求；读操作不记录，避免放大日志。
/// </summary>
public sealed class ServerContainerAuditFilter(
    AuditEventWriter audit,
    IClock clock) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var method = http.Request.Method;

        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method))
        {
            return await next(context);
        }

        var actor = ActorContext.From(http);
        object? result;
        Exception? failure = null;

        try
        {
            result = await next(context);
        }
        catch (Exception ex)
        {
            failure = ex;
            throw;
        }
        finally
        {
            try
            {
                var route = http.GetRouteData()?.Values;
                await audit.WriteAsync(
                    "server.container." + ResolveAction(method, route),
                    actor.Id,
                    actor.Name,
                    "server",
                    route?["id"]?.ToString() ?? string.Empty,
                    JsonSerializer.Serialize(new
                    {
                        method,
                        path = http.Request.Path.Value,
                        container = route?["containerId"]?.ToString(),
                        name = route?["name"]?.ToString(),
                        operation = route?["action"]?.ToString(),
                        failed = failure is not null,
                        error = failure?.GetBaseException().Message,
                        at = clock.UtcNow,
                    }),
                    actor.IpAddress,
                    CancellationToken.None,
                    result: failure is null ? "success" : "failure");
            }
            catch
            {
                // 审计不可用时不能反向影响容器操作结果。
            }
        }

        return result;
    }

    private static string ResolveAction(string method, RouteValueDictionary? route)
    {
        var operation = route?["action"]?.ToString()?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(operation))
        {
            return operation;
        }

        if (route?["name"] is not null)
        {
            return method switch
            {
                "PUT" => "stack.deploy",
                "DELETE" => "stack.remove",
                _ => "stack.update",
            };
        }

        if (route?["containerId"] is not null)
        {
            return "container.update";
        }

        return method switch
        {
            "POST" => "create",
            "PUT" => "deploy",
            _ => "remove",
        };
    }
}
