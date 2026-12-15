using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Identity.Settings;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Security;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>
/// 网关的 opaque → 内部 JWT 兑换。校验令牌、会话、客户端、用户、资源与必需 Scope，
/// 再把令牌交给 InternalTokenService（先缓存、未命中回源签发）。
/// </summary>
public sealed class OpaqueTokenExchange(
    AccessTokenStore accessTokens,
    InternalTokenService internalTokens,
    IdpSettingsStore settingsStore,
    ILogger<OpaqueTokenExchange> logger) : IOpaqueTokenExchange
{
    public async Task<OpaqueTokenExchangeResult> ExchangeAsync(
        string rawAccessToken,
        string expectedResourceIdentifier,
        IReadOnlyCollection<string> requiredScopes,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawAccessToken)
            || string.IsNullOrWhiteSpace(expectedResourceIdentifier))
        {
            return OpaqueTokenExchangeResult.Invalid();
        }

        var settings = await settingsStore.GetAsync(cancellationToken);
        var tokenHash = TokenHash.Compute(rawAccessToken);
        var record = await accessTokens.FindActiveForGatewayAsync(
            tokenHash,
            settings.Security.Session.AdminAbsoluteLifetime,
            CardoPermissions.PlatformAdmin,
            cancellationToken);

        // aud 不匹配与令牌不存在不可区分，避免探测其他资源的令牌。
        if (record is null
            || !string.Equals(
                record.ResourceIdentifier,
                expectedResourceIdentifier,
                StringComparison.Ordinal))
        {
            return OpaqueTokenExchangeResult.Invalid();
        }

        var granted = record.Scope
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);

        var missing = requiredScopes
            .Where(scope => !granted.Contains(scope))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (missing.Count > 0)
        {
            return OpaqueTokenExchangeResult.Insufficient(missing, record.ClientId);
        }

        try
        {
            var internalToken = await internalTokens.GetOrIssueAsync(record, cancellationToken);
            return internalToken is null
                ? OpaqueTokenExchangeResult.Invalid(record.ClientId)
                : OpaqueTokenExchangeResult.Success(
                    internalToken.Token,
                    internalToken.ExpiresAt,
                    record.ClientId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 会话撤销、资源/客户端/用户停用、签发失败统一按无效令牌处理，
            // 不把内部异常文本传给网关，也不记录明文令牌。
            logger.LogWarning(
                ex,
                "内部 JWT 签发失败：client_id={ClientId} resource={Resource} token={TokenHint}。",
                record.ClientId,
                record.ResourceIdentifier,
                tokenHash[..8]);
            return OpaqueTokenExchangeResult.Invalid();
        }
    }
}
