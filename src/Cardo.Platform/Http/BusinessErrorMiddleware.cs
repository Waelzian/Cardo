using Cardo.Data;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.Platform.Http;

/// <summary>把业务错误与数据库并发/唯一冲突统一转换成新错误契约 JSON。</summary>
public sealed class BusinessErrorMiddleware(
    RequestDelegate next,
    ApiErrorWriter writer,
    ILogger<BusinessErrorMiddleware> logger)
{
    public const string RequestIdHeader = RequestTrace.Header;
    public const string RequestIdItemKey = RequestTrace.ItemKey;

    public async Task InvokeAsync(HttpContext context)
    {
        RequestTrace.GetOrCreate(context);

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

            await writer.WriteAsync(
                context,
                ex.StatusCode,
                ex.Code,
                ex.Message,
                ex.Errors,
                ex.Details);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogInformation(ex, "并发更新冲突：{Path}", context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            await writer.WriteAsync(
                context,
                StatusCodes.Status409Conflict,
                "conflict",
                "记录已被其他操作修改，请刷新后重试。");
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out var constraint))
        {
            logger.LogInformation(ex, "唯一约束冲突 {Constraint}：{Path}", constraint, context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            await writer.WriteAsync(
                context,
                StatusCodes.Status409Conflict,
                "conflict",
                "记录已存在或与现有数据冲突。");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "未处理的请求异常：{Path}", context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            IReadOnlyDictionary<string, object?>? details = null;

            if (context.RequestServices.GetService<IHostEnvironment>()?.IsDevelopment() == true)
            {
                details = new Dictionary<string, object?>
                {
                    ["exception"] = ex.GetType().FullName,
                    ["message"] = ex.Message,
                };
            }

            await writer.WriteAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "internal_error",
                "服务器内部错误。",
                details: details);
        }
    }
}
