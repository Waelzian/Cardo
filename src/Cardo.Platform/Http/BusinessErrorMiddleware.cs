using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Cardo.Data;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Platform.Http;

/// <summary>
/// 把业务错误与数据库并发/唯一冲突统一转换成 JSON，端点里不必逐个 catch。
/// 服务器控制面（<c>/api/servers</c>、<c>/server-agent</c>）使用 M3 契约的
/// <c>{ error: { code, message, details, requestId } }</c> 包络；其余模块保持既有扁平结构。
/// </summary>
public sealed class BusinessErrorMiddleware(RequestDelegate next, ILogger<BusinessErrorMiddleware> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public const string RequestIdHeader = "X-Request-Id";
    public const string RequestIdItemKey = "cardo.request_id";

    public async Task InvokeAsync(HttpContext context)
    {
        var serverApi = IsServerApi(context.Request.Path);

        if (serverApi)
        {
            var requestId = ResolveRequestId(context);
            context.Items[RequestIdItemKey] = requestId;
            context.Response.Headers[RequestIdHeader] = requestId;
        }

        try
        {
            await next(context);
        }
        catch (BusinessErrorException ex)
        {
            if (context.Response.HasStarted)
            {
                logger.LogWarning(ex, "响应已开始写入，无法转换为业务错误。");
                throw;
            }

            await WriteAsync(context, serverApi, ex.StatusCode, ex.Code, ex.Message, ex.Errors, ex.Details);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogInformation(ex, "并发更新冲突：{Path}", context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            await WriteAsync(
                context,
                serverApi,
                StatusCodes.Status409Conflict,
                "conflict",
                "记录已被其他操作修改，请刷新后重试。",
                null,
                null);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out var constraint))
        {
            logger.LogInformation(ex, "唯一约束冲突 {Constraint}：{Path}", constraint, context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            await WriteAsync(
                context,
                serverApi,
                StatusCodes.Status409Conflict,
                "conflict",
                "记录已存在或与现有数据冲突。",
                null,
                null);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "未处理的请求异常：{Path}", context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            IReadOnlyDictionary<string, object?>? details = null;

            if (serverApi
                && context.RequestServices.GetService<IHostEnvironment>()?.IsDevelopment() == true)
            {
                details = new Dictionary<string, object?>
                {
                    ["exception"] = ex.GetType().FullName,
                    ["message"] = ex.Message,
                };
            }

            await WriteAsync(
                context,
                serverApi,
                StatusCodes.Status500InternalServerError,
                "internal_error",
                "服务器内部错误。",
                null,
                details);
        }
    }

    private static async Task WriteAsync(
        HttpContext context,
        bool serverApi,
        int statusCode,
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? errors,
        IReadOnlyDictionary<string, object?>? details)
    {
        var requestId = serverApi
            ? context.Items[RequestIdItemKey] as string ?? ResolveRequestId(context)
            : null;

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";

        if (requestId is not null)
        {
            context.Response.Headers[RequestIdHeader] = requestId;
        }

        object payload;

        if (serverApi)
        {
            var merged = details is null
                ? new Dictionary<string, object?>()
                : new Dictionary<string, object?>(details);

            if (errors is { Count: > 0 })
            {
                merged["fields"] = errors;
            }

            payload = new
            {
                error = new
                {
                    code,
                    message,
                    details = merged.Count > 0 ? merged : null,
                    requestId,
                },
            };
        }
        else
        {
            var legacy = new Dictionary<string, object?>
            {
                ["code"] = code,
                ["message"] = message,
            };

            if (errors is { Count: > 0 })
            {
                legacy["errors"] = errors;
            }

            if (details is { Count: > 0 })
            {
                legacy["details"] = details;
            }

            payload = legacy;
        }

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }

    private static bool IsServerApi(PathString path)
        => path.StartsWithSegments("/api/servers", StringComparison.OrdinalIgnoreCase)
           || path.StartsWithSegments("/server-agent", StringComparison.OrdinalIgnoreCase);

    private static string ResolveRequestId(HttpContext context)
    {
        var supplied = context.Request.Headers[RequestIdHeader].ToString().Trim();

        if (supplied.Length is > 0 and <= 128 && supplied.All(char.IsAscii))
        {
            return supplied;
        }

        return Guid.CreateVersion7().ToString();
    }
}
