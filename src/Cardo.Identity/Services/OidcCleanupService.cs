using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>定期清理过期授权请求、授权码、令牌与会话。多实例下天然幂等。</summary>
public sealed class OidcCleanupService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<OidcCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "OIDC 清理任务失败。");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;

        var requests = provider.GetRequiredService<AuthorizationRequestStore>();
        var codes = provider.GetRequiredService<AuthorizationCodeStore>();
        var access = provider.GetRequiredService<AccessTokenStore>();
        var refresh = provider.GetRequiredService<RefreshTokenStore>();
        var deviceCodes = provider.GetRequiredService<DeviceCodeStore>();
        var sessions = provider.GetRequiredService<SessionStore>();
        var signingKeys = provider.GetRequiredService<SigningKeyService>();
        var loginChallenges = provider.GetRequiredService<LoginChallengeStore>();

        var now = clock.UtcNow;

        var requestCount = await requests.PurgeExpiredAsync(now.AddDays(-1), cancellationToken);
        var codeCount = await codes.PurgeExpiredAsync(now.AddDays(-1), cancellationToken);
        var accessCount = await access.PurgeExpiredAsync(now.AddDays(-1), cancellationToken);
        var refreshCount = await refresh.PurgeExpiredAsync(now.AddDays(-30), cancellationToken);
        var deviceCount = await deviceCodes.PurgeExpiredAsync(now.AddDays(-1), cancellationToken);
        var sessionCount = await sessions.PurgeExpiredAsync(now.AddDays(-7), cancellationToken);
        var challengeCount = await loginChallenges.PurgeExpiredAsync(cancellationToken);
        await signingKeys.PurgeAsync(cancellationToken);

        logger.LogInformation(
            "OIDC 清理完成：requests={Requests}, codes={Codes}, access={Access}, refresh={Refresh}, devices={Devices}, sessions={Sessions}, challenges={Challenges}。",
            requestCount,
            codeCount,
            accessCount,
            refreshCount,
            deviceCount,
            sessionCount,
            challengeCount);
    }
}
