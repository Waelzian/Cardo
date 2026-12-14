using System.Text;
using System.Text.Json;
using Cardo.Identity.Contracts;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 启动后把面板 OIDC 客户端的回调同步到 IdP。IdP 可能比控制面晚启动，
/// 因此失败不阻塞控制面，只在健康检查中标记未就绪并定期重试。
/// </summary>
public sealed class PanelClientRegistrationService(
    IServiceScopeFactory scopeFactory,
    IOptions<PanelOptions> panelOptions,
    PanelClientRegistrationState state,
    ILogger<PanelClientRegistrationService> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstRetryDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RegisterAsync(stoppingToken);
                state.SetSuccess();
                logger.LogInformation("面板 OIDC 客户端回调已与 IdP 同步。");
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                state.SetFailure(ex.Message);
                logger.LogWarning(
                    ex,
                    "同步面板 OIDC 客户端失败；{Delay} 后重试。若持续失败，请用 break-glass 登录并检查 "
                    + "Panel:Oidc:ClientSecret 与 Idp:InternalApiToken。",
                    delay);
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = RetryDelay;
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
                ? $"面板客户端密钥与 IdP 不一致：{message} 请用 break-glass 登录后轮换两侧密钥。"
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
