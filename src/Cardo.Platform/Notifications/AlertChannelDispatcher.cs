using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Platform.Notifications;

/// <summary>
/// 多渠道告警通知分发器：按级别与恢复策略筛选已启用渠道并并行/隔离投递。
/// </summary>
public sealed class AlertChannelDispatcher(
    CardoDbContext db,
    AlertChannelSecretProtector protector,
    IHttpClientFactory httpClientFactory,
    ILogger<AlertChannelDispatcher> logger)
{
    public const string HttpClientName = "platform-alert-channel";
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    public async Task<AlertChannelDispatchResult> DispatchAsync(
        AlertNotificationMessage message,
        CancellationToken cancellationToken,
        Guid? environmentId = null)
    {
        var query = db.AlertNotificationChannels
            .AsNoTracking()
            .Where(x => x.Enabled);

        if (environmentId is { } envId)
        {
            query = query.Where(x => x.EnvironmentId == envId);
        }

        var channels = await query
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var messageRank = AlertChannelSeverities.Rank(message.Severity);
        var attempted = 0;
        var errors = new List<string>();

        foreach (var channel in channels)
        {
            if (messageRank < AlertChannelSeverities.Rank(channel.MinSeverity))
            {
                continue;
            }

            if (message.Resolved && !channel.NotifyOnResolved)
            {
                continue;
            }

            attempted++;
            var result = await SendSingleAsync(channel, message, cancellationToken);
            if (!result.Success && !string.IsNullOrWhiteSpace(result.Error))
            {
                errors.Add($"{channel.Name}：{result.Error}");
            }
        }

        return new AlertChannelDispatchResult(attempted, errors);
    }

    public async Task<AlertChannelSendResult> SendSingleAsync(
        AlertNotificationChannel channel,
        AlertNotificationMessage message,
        CancellationToken cancellationToken)
    {
        var rawUrl = protector.Unprotect(channel.EncryptedUrl);
        if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri))
        {
            return new AlertChannelSendResult(false, "渠道地址无法解密或格式无效。");
        }

        var secret = channel.EncryptedSecret is null ? null : protector.Unprotect(channel.EncryptedSecret);
        if (channel.EncryptedSecret is not null && secret is null)
        {
            return new AlertChannelSendResult(false, "渠道签名密钥无法解密，请重新保存。");
        }

        try
        {
            await SafeOutboundHttp.EnsureAllowedAsync(uri, cancellationToken);
            using var request = AlertChannelPayloads.BuildRequest(channel.Kind, uri, secret, message);
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(SendTimeout);

            using var response = await client.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                return new AlertChannelSendResult(false, $"HTTP {(int)response.StatusCode}");
            }

            AlertChannelPayloads.ValidateResponseBody(channel.Kind, body);
            return new AlertChannelSendResult(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var reason = ex is OperationCanceledException ? "请求超时（5s）。" : ex.Message;
            logger.LogWarning(ex, "发送告警通知渠道失败：channel={ChannelId} kind={Kind}", channel.Id, channel.Kind);
            return new AlertChannelSendResult(false, reason);
        }
    }
}
