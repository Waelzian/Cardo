using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Security;
using Mc609.IdP.Stores;
using Microsoft.AspNetCore.Http;

namespace Mc609.IdP.Services.Grants;

/// <summary>设备码轮询。approved 状态先原子消费，再签发令牌。</summary>
public sealed class DeviceCodeGrantHandler(
    DeviceCodeStore deviceCodes,
    TokenIssuer issuer)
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

        var consumed = await deviceCodes.TryConsumeAsync(hash, client.ClientId, cancellationToken);
        if (consumed is null)
        {
            throw new OidcTokenException("invalid_grant", "设备码已被使用。");
        }

        return await issuer.IssueForDeviceAsync(consumed, client, cancellationToken);
    }
}
