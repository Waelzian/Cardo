using System.Text.Json;
using Cardo.Data;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Host.Infrastructure;

/// <summary>把业务错误与数据库并发/唯一冲突统一转换成 JSON，端点里不必逐个 catch。</summary>
public sealed class BusinessErrorMiddleware(RequestDelegate next, ILogger<BusinessErrorMiddleware> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context)
    {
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

            await WriteAsync(context, ex.StatusCode, ex.Code, ex.Message, ex.Errors);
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
                StatusCodes.Status409Conflict,
                "conflict",
                "记录已被其他操作修改，请刷新后重试。",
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
                StatusCodes.Status409Conflict,
                "conflict",
                "记录已存在或与现有数据冲突。",
                null);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "未处理的请求异常：{Path}", context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            await WriteAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "internal_error",
                "服务器内部错误。",
                null);
        }
    }

    private static async Task WriteAsync(
        HttpContext context,
        int statusCode,
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? errors)
    {
        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";

        var payload = new Dictionary<string, object?>
        {
            ["code"] = code,
            ["message"] = message,
        };

        if (errors is { Count: > 0 })
        {
            payload["errors"] = errors;
        }

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
