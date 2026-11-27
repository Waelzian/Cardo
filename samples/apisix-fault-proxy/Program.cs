using System.Net;
using Microsoft.AspNetCore.Server.Kestrel.Core;

// 本地验收专用：转发 APISIX Admin API，并让第 N 个写请求返回 500。
// 只用于 samples/ 下的演示，不进入控制面板部署。
var builder = WebApplication.CreateBuilder(args);

var listenAddress = builder.Configuration["FaultProxy:ListenAddress"] ?? "0.0.0.0";
var listenPort = int.TryParse(builder.Configuration["FaultProxy:ListenPort"], out var parsedPort)
    ? parsedPort
    : 9281;
var target = builder.Configuration["FaultProxy:Target"] ?? "http://127.0.0.1:9181";
var failOnWrite = int.TryParse(builder.Configuration["FaultProxy:FailOnWrite"], out var parsedFail)
    ? parsedFail
    : 3;
var failureStatus = int.TryParse(builder.Configuration["FaultProxy:FailureStatus"], out var parsedStatus)
    ? parsedStatus
    : 500;
// 验收“结果未知”时用：所有写请求都失败，重试也无法成功。
var failAllWrites = bool.TryParse(builder.Configuration["FaultProxy:FailAllWrites"], out var parsedAll)
    && parsedAll;
// 可选延迟：用于制造 modifiedIndex 前置校验的并发窗口。
var delayMs = int.TryParse(builder.Configuration["FaultProxy:DelayMs"], out var parsedDelay)
    ? Math.Max(parsedDelay, 0)
    : 0;
var delayWritesMs = int.TryParse(builder.Configuration["FaultProxy:DelayWritesMs"], out var parsedWriteDelay)
    ? Math.Max(parsedWriteDelay, 0)
    : 0;
// 验收错误正文脱敏：失败时把请求体原样回显（含密钥），用于确认面板落库前已脱敏。
var echoBody = bool.TryParse(builder.Configuration["FaultProxy:EchoBody"], out var parsedEcho)
    && parsedEcho;

builder.WebHost.ConfigureKestrel(options =>
{
    if (listenAddress is "0.0.0.0" or "*")
    {
        options.ListenAnyIP(listenPort);
    }
    else if (IPAddress.TryParse(listenAddress, out var ip))
    {
        options.Listen(ip, listenPort);
    }
    else
    {
        options.ListenLocalhost(listenPort);
    }
});

var app = builder.Build();
var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
{
    Timeout = TimeSpan.FromSeconds(15),
};

var writeCount = 0;
var lockState = new object();

app.MapGet("/__fault/status", () => Results.Json(new
{
    target,
    fail_on_write = failOnWrite,
    failure_status = failureStatus,
    fail_all_writes = failAllWrites,
    write_count = Volatile.Read(ref writeCount),
}));

app.MapPost("/__fault/reset", () =>
{
    Interlocked.Exchange(ref writeCount, 0);
    return Results.Ok(new { reset = true });
});

app.Map("/{**path}", async (HttpContext context) =>
{
    // 只统计真正改配置的 apply 写请求；schema/validate 也走 POST，但不应消耗故障计数。
    var isWrite = context.Request.Method is "PUT" or "PATCH" or "DELETE";
    var fail = false;

    if (isWrite)
    {
        var current = Interlocked.Increment(ref writeCount);
        lock (lockState)
        {
            fail = failAllWrites || current == failOnWrite;
        }
    }

    if (delayMs > 0)
    {
        await Task.Delay(delayMs);
    }

    if (isWrite && delayWritesMs > 0)
    {
        await Task.Delay(delayWritesMs);
    }

    if (fail)
    {
        context.Request.EnableBuffering();
        var echo = await new StreamReader(context.Request.Body).ReadToEndAsync();
        context.Response.StatusCode = failureStatus;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(
            System.Text.Json.JsonSerializer.Serialize(new
            {
                code = "injected_failure",
                message = echoBody && echo.Length > 0
                    ? $"fault proxy injected failure. request: {echo}"
                    : $"fault proxy injected failure on write #{failOnWrite}.",
            }));
        return;
    }

    using var request = new HttpRequestMessage(
        new HttpMethod(context.Request.Method),
        new Uri(new Uri(target.TrimEnd('/') + "/"),
            context.Request.Path.Value?.TrimStart('/') + context.Request.QueryString));

    foreach (var header in context.Request.Headers)
    {
        if (header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase)
            || header.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        request.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
    }

    if (context.Request.ContentLength is > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
    {
        request.Content = new StreamContent(context.Request.Body);
    }

    try
    {
        using var response = await http.SendAsync(request, context.RequestAborted);
        context.Response.StatusCode = (int)response.StatusCode;

        if (response.Content.Headers.ContentType is { } contentType)
        {
            context.Response.ContentType = contentType.ToString();
        }

        await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        context.Response.StatusCode = StatusCodes.Status502BadGateway;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(
            System.Text.Json.JsonSerializer.Serialize(new
            {
                code = "upstream_unreachable",
                message = "fault proxy cannot reach APISIX Admin API.",
            }));
    }
});

app.Run();
