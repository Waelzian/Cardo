using System.Net;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Endpoints;

/// <summary>无法安全重定向时的最小错误页。只输出转义后的固定文案，不回显请求参数。</summary>
public static class OidcHtmlError
{
    public static async Task WriteAsync(
        HttpContext context,
        string title,
        string message,
        int statusCode = 400)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";

        var safeTitle = WebUtility.HtmlEncode(title);
        var safeMessage = WebUtility.HtmlEncode(message);

        await context.Response.WriteAsync($$"""
            <!doctype html>
            <html lang="zh-CN">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>{{safeTitle}}</title>
              <style>
                :root { color-scheme: light; }
                body { margin: 0; min-height: 100vh; display: grid; place-items: center; background: #f5f5f5; font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", "Microsoft YaHei", sans-serif; color: #1f1f1f; }
                main { width: min(480px, calc(100% - 32px)); box-sizing: border-box; padding: 32px; background: #fff; border: 1px solid #e8e8e8; border-radius: 12px; }
                h1 { margin: 0 0 12px; font-size: 20px; line-height: 1.4; }
                p { margin: 0 0 24px; color: #595959; line-height: 1.7; }
                a { color: #1f6feb; text-decoration: none; }
                a:hover { text-decoration: underline; }
              </style>
            </head>
            <body>
              <main>
                <h1>{{safeTitle}}</h1>
                <p>{{safeMessage}}</p>
                <a href="/">返回首页</a>
              </main>
            </body>
            </html>
            """);
    }
}
