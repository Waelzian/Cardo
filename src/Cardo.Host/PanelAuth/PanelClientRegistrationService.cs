using System.Text;
using System.Text.Json;
using Cardo.Identity.Contracts;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 周期性校验并同步面板 OIDC 客户端到 IdP。IdP 可能比控制面晚启动，
/// 失败不阻塞控制面，但健康检查持续报告未就绪并每 5 分钟重试。
/// </summary>
public sealed class PanelClientRegistrationService(
    IServiceScopeFactory scopeFactory,
    IOptions<PanelOptions> panelOptions,
    PanelClientRegistrationState state,
    ILogger<PanelClientRegistrationService> logger) : BackgroundService
{
    private static readonly TimeSpan SyncInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastHealthy = false;
        var failureLogged = false;
        var delay = TimeSpan.Zero;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RegisterAsync(stoppingToken);
                state.SetSuccess();

                if (!lastHealthy)
                {
                    logger.LogInformation("面板 OIDC 客户端已与 IdP 同步。");
                }

                lastHealthy = true;
                failureLogged = false;
                delay = SyncInterval;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                state.SetFailure(ex.Message);

                if (!failureLogged)
                {
                    logger.LogWarning(
                        ex,
                        "同步面板 OIDC 客户端失败；每 {Delay} 重试。若持续失败，请在本机执行 "
                        + "cardo admin repair-panel-client，并检查 Panel:Oidc:ClientSecret 与 Idp:InternalApiToken。",
                        RetryInterval);
                    failureLogged = true;
                }
                else
                {
                    logger.LogDebug(ex, "同步面板 OIDC 客户端仍失败，稍后重试。");
                }

                lastHealthy = false;
                delay = RetryInterval;
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task RegisterAsync(CancellationToken cancellationToken)
    {
        var options = panelOptions.Value;
        var registration = new PanelClientRegistration(
            options.Oidc.ClientId,
            options.Oidc.ClientSecret,
            options.NormalizedPublicBaseUrl());

        using var scope = scopeFactory.CreateScope();
        var idp = scope.ServiceProvider.GetRequiredService<IdpProxyClient>();

        using var content = new StringContent(
            JsonSerializer.Serialize(registration),
            Encoding.UTF8,
            "application/json");

        using var response = await idp.SendServiceAsync(
            HttpMethod.Put,
            "/api/internal/panel-client",
            content,
            source: null,
            cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var message = TryReadMessage(body)
                      ?? $"IdP 返回 {(int)response.StatusCode}。";

        throw new InvalidOperationException(
            response.StatusCode == System.Net.HttpStatusCode.Conflict
                ? $"面板客户端与 IdP 不一致：{message} 请在本机执行 cardo admin repair-panel-client 修复。"
                : message);
    }

    private static string? TryReadMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.TryGetProperty("message", out var message))
            {
                return message.GetString();
            }

            if (root.TryGetProperty("detail", out var detail))
            {
                return detail.GetString();
            }
        }
        catch (JsonException)
        {
            // 非 JSON 响应只保留状态码。
        }

        return null;
    }
}
