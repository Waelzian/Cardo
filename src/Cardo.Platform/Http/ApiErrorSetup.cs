using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Platform.Http;

/// <summary>注册统一错误输出、ProblemDetails 字段映射与追踪中间件。</summary>
public static class ApiErrorSetup
{
    public static IServiceCollection AddCardoApiErrors(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<BusinessErrorOptions>(
            configuration.GetSection(BusinessErrorOptions.SectionName));
        services.AddSingleton<ApiErrorWriter>();
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                var problem = context.ProblemDetails;
                var traceId = RequestTrace.GetOrCreate(context.HttpContext);

                if (problem is ValidationProblemDetails validation && validation.Errors.Count > 0)
                {
                    problem.Extensions["fieldErrors"] = validation.Errors;
                    validation.Errors.Clear();
                }

                problem.Extensions["code"] = problem.Status == StatusCodes.Status400BadRequest
                    ? ApiErrorCodes.ValidationFailed
                    : problem.Type is not null && problem.Type.EndsWith("/validation", StringComparison.Ordinal)
                        ? ApiErrorCodes.ValidationFailed
                        : "request_failed";
                problem.Extensions["message"] = problem.Detail ?? problem.Title ?? "请求失败。";
                problem.Extensions["traceId"] = traceId;
            };
        });

        return services;
    }
}
