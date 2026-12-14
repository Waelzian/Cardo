using System.Net.Http.Headers;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 身份管理与账户 API 的 BFF 代理。浏览器只带面板 Cookie；Host 用用户 access token
/// 服务端调用 IdP，浏览器看不到令牌，也不需要跨 origin Cookie。
/// </summary>
public static class IdentityProxyEndpoints
{
    private static readonly string[] Methods =
        [HttpMethods.Get, HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete];

    public static void MapIdentityProxyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapMethods("/api/identity/{**path}", Methods, ForwardAsync)
            .RequireAuthorization(CardoDefaults.AccountSessionPolicy);

        app.MapMethods("/api/account/{**path}", Methods, ForwardAsync)
            .RequireAuthorization(CardoDefaults.AccountSessionPolicy);
    }

    private static async Task ForwardAsync(
        HttpContext context,
        PanelSessionService sessions,
        IdpProxyClient idp)
    {
        var sid = context.User.FindFirst(CardoDefaults.SessionIdClaim)?.Value
                  ?? throw new InvalidOperationException("面板会话缺少 sid。");

        var accessToken = await sessions.GetAccessTokenAsync(sid, context.RequestAborted);
        var target = context.Request.Path.Value + context.Request.QueryString;

        HttpContent? content = null;
        if (HttpMethods.IsPost(context.Request.Method)
            || HttpMethods.IsPut(context.Request.Method)
            || HttpMethods.IsPatch(context.Request.Method))
        {
            content = new StreamContent(context.Request.Body);

            if (!MediaTypeHeaderValue.TryParse(
                    context.Request.ContentType ?? "application/octet-stream",
                    out var contentType))
            {
                throw new BusinessErrorException(
                    StatusCodes.Status415UnsupportedMediaType,
                    "unsupported_media_type",
                    "请求 Content-Type 不合法。");
            }

            content.Headers.ContentType = contentType;
        }

        using var response = await idp.SendUserAsync(
            new HttpMethod(context.Request.Method),
            target,
            accessToken,
            content,
            context.Request,
            context.RequestAborted);

        context.Response.StatusCode = (int)response.StatusCode;

        CopyResponseHeader(context, response, "Content-Type");
        CopyResponseHeader(context, response, "WWW-Authenticate");
        CopyResponseHeader(context, response, "X-Request-Id");
        CopyResponseHeader(context, response, "Retry-After");

        await using var body = await response.Content.ReadAsStreamAsync(context.RequestAborted);
        await body.CopyToAsync(context.Response.Body, context.RequestAborted);

        // Step-up 或因子变更后立即刷新 observation，避免面板缓存继续返回旧的 elevated_at。
        // 用路径段精确匹配，避免查询参数里出现同名字样时误触发刷新。
        var credentialChanged =
            context.Request.Path.StartsWithSegments(
                "/api/account/step-up", StringComparison.OrdinalIgnoreCase)
            || context.Request.Path.StartsWithSegments(
                "/api/account/mfa", StringComparison.OrdinalIgnoreCase);

        var stepUpSucceeded = response.IsSuccessStatusCode
                              && HttpMethods.IsPost(context.Request.Method)
                              && credentialChanged;

        if (stepUpSucceeded)
        {
            await sessions.RefreshObservationAsync(sid, context.RequestAborted);
        }
    }

    private static void CopyResponseHeader(HttpContext context, HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var values)
            || response.Content.Headers.TryGetValues(name, out values))
        {
            context.Response.Headers[name] = values.ToArray();
        }
    }
}
