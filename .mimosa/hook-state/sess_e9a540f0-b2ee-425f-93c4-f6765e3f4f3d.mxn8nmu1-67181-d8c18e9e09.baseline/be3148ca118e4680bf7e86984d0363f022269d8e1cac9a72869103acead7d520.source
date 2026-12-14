using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Services.Grants;

/// <summary>
/// 设备码轮询。approved 状态在令牌事务内原子消费；消费、授权重查与签发
/// 要么全部成功，要么回滚恢复为 approved 供客户端重试。
/// </summary>
public sealed class DeviceCodeGrantHandler(
    DeviceCodeStore deviceCodes,
    SessionStore sessions,
    OidcGrantPolicy policy,
    TokenIssuer issuer,
    InternalTokenService internalTokens,
    TokenGrantTransaction grantTransaction,
    IdpSettingsStore settingsStore)
{
    public async Task<TokenResponse> HandleAsync(
        OidcClient client,
        IFormCollection form,
        CancellationToken cancellationToken)
    {
        if (client.Type != OidcClientTypes.Device)
        {
            throw new OidcTokenException("unauthorized_client", "该客户端不能使用设备授权流程。");
        }

        var deviceCode = form["device_code"].ToString();
        if (string.IsNullOrWhiteSpace(deviceCode))
        {
            throw new OidcTokenException("invalid_request", "缺少 device_code。");
        }

        var hash = SecureTokens.Hash(deviceCode);
        var poll = await deviceCodes.PollAsync(hash, client.ClientId, cancellationToken);

        switch (poll.State)
        {
            case DevicePollState.Pending:
                throw new OidcTokenException("authorization_pending", "等待用户在浏览器中确认。");
            case DevicePollState.SlowDown:
                throw new OidcTokenException("slow_down", "轮询过快，请增加间隔。");
            case DevicePollState.Denied:
                throw new OidcTokenException("access_denied", "用户拒绝了设备授权。");
            case DevicePollState.Expired:
                throw new OidcTokenException("expired_token", "设备码已过期。");
            case DevicePollState.Consumed:
            case DevicePollState.NotFound:
                throw new OidcTokenException("invalid_grant", "设备码无效。");
        }

        var approved = poll.Record
                       ?? throw new OidcTokenException("invalid_grant", "设备码无效。");

        if (approved.UserId is null || approved.Sid is null)
        {
            throw new OidcTokenException("invalid_grant", "设备授权缺少用户信息。");
        }

        var sessionSettings = (await settingsStore.GetAsync(cancellationToken)).Security.Session;

        await using var grant = grantTransaction;
        await grant.BeginAsync(cancellationToken);

        if (!await sessions.LockForGrantAsync(
                approved.Sid.Value,
                requireActive: false,
                sessionSettings.AdminAbsoluteLifetime,
                CardoPermissions.PlatformAdmin,
                grant.ActiveTransaction,
                cancellationToken))
        {
            await grant.RollbackAsync(cancellationToken);
            throw new OidcTokenException("invalid_grant", "关联会话已失效。");
        }

        var consumed = await deviceCodes.TryConsumeAsync(
            hash,
            client.ClientId,
            grant.ActiveTransaction,
            cancellationToken);

        if (consumed is null)
        {
            await grant.RollbackAsync(cancellationToken);
            throw new OidcTokenException("invalid_grant", "设备码已被使用。");
        }

        var scopes = TokenIssuer
            .SplitScopes(consumed.GrantedScope ?? consumed.Scope)
            .Where(scope => scope != CardoScopes.OfflineAccess || consumed.OfflineAccessGranted)
            .ToList();

        OidcClient currentClient;
        try
        {
            currentClient = await policy.RequireCurrentAuthorizationAsync(
                consumed.ClientId,
                consumed.UserId!.Value,
                consumed.ResourceIdentifier,
                scopes,
                consumed.OfflineAccessGranted,
                cancellationToken);
        }
        catch (OidcTokenException)
        {
            // 设备码没有令牌族；消费后拒绝，避免客户端反复轮询。
            await grant.CommitAsync(cancellationToken);
            throw;
        }

        var issued = await issuer.IssueForDeviceAsync(
            consumed,
            currentClient,
            grant.ActiveTransaction,
            cancellationToken);

        await grant.CommitAsync(cancellationToken);

        // 预烘焙在提交后执行：回滚不会留下孤儿缓存，读取的也是已提交状态。
        await internalTokens.PrebakeAsync(issued.AccessRecord, cancellationToken);
        return issued.Response;
    }
}