using System.Net;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Endpoints;

/// <summary>无 id_token_hint 的退出确认页。表单同源 POST，避免 GET 退出 CSRF。</summary>
public static class OidcLogoutConfirmPage
{
    public static async Task WriteAsync(
        HttpContext context,
        string userName,
        string? clientId,
        string? postLogoutRedirectUri,
        string? state,
        string confirmToken,
        string? notice = null,
        string? cancelUrl = null)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";

        var safeUser = WebUtility.HtmlEncode(userName);
        var clientField = Hidden("client_id", clientId);
        var redirectField = Hidden("post_logout_redirect_uri", postLogoutRedirectUri);
        var stateField = Hidden("state", state);
        var tokenField = Hidden("confirm_token", confirmToken);
        var noticeHtml = string.IsNullOrWhiteSpace(notice)
            ? string.Empty
            : $"<p>{WebUtility.HtmlEncode(notice)}</p>";
        var safeCancelUrl = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(cancelUrl) ? "/" : cancelUrl);

        await context.Response.WriteAsync($$"""
            <!doctype html>
            <html lang="zh-CN">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>确认退出</title>
              <style>
                :root { color-scheme: light; }
                body { margin: 0; min-height: 100vh; display: grid; place-items: center; background: #f5f5f5; font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", "Microsoft YaHei", sans-serif; color: #1f1f1f; }
                main { width: min(440px, calc(100% - 32px)); box-sizing: border-box; padding: 32px; background: #fff; border: 1px solid #e8e8e8; border-radius: 12px; }
                h1 { margin: 0 0 12px; font-size: 20px; }
                p { margin: 0 0 24px; color: #595959; line-height: 1.7; }
                button, a.button { display: inline-block; padding: 8px 18px; border-radius: 6px; border: 0; font-size: 14px; cursor: pointer; text-decoration: none; }
                button { background: #1f6feb; color: #fff; }
                a.button { background: #f0f0f0; color: #1f1f1f; margin-left: 8px; }
              </style>
            </head>
            <body>
              <main>
                <h1>确认退出</h1>
                <p>当前登录账号：{{safeUser}}。退出后，本设备的平台会话与相关令牌将立即失效。</p>
                {{noticeHtml}}
                <form method="post" action="/connect/endsession">
                  {{clientField}}
                  {{redirectField}}
                  {{stateField}}
                  {{tokenField}}
                  <input type="hidden" name="confirm" value="1">
                  <button type="submit">退出登录</button>
                  <a class="button" href="{{safeCancelUrl}}">取消</a>
                </form>
              </main>
            </body>
            </html>
            """);
    }

    private static string Hidden(string name, string? value)
        => string.IsNullOrEmpty(value)
            ? string.Empty
            : $"""<input type="hidden" name="{WebUtility.HtmlEncode(name)}" value="{WebUtility.HtmlEncode(value)}">""";
}
