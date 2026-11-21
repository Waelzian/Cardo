using System.Net;
using System.Text;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Services;

/// <summary>token 端点客户端认证：Basic 优先于 body，两种方式同时出现视为参数冲突。</summary>
public sealed class ClientAuthenticator(ClientStore clients, IClock clock)
{
    public async Task<ClientAuthResult> AuthenticateAsync(
        HttpRequest request,
        IFormCollection form,
        CancellationToken cancellationToken)
    {
        var basic = ReadBasic(request);
        var bodyClientId = form["client_id"].ToString();
        var bodySecret = form["client_secret"].ToString();

        if (basic is not null && !string.IsNullOrEmpty(bodySecret))
        {
            return ClientAuthResult.Fail("invalid_request", "不能同时使用 Basic 和请求体中的客户端密钥。");
        }

        if (basic is not null
            && !string.IsNullOrEmpty(bodyClientId)
            && !string.Equals(basic.Value.ClientId, bodyClientId, StringComparison.Ordinal))
        {
            return ClientAuthResult.Fail("invalid_request", "Basic 与请求体中的 client_id 不一致。");
        }

        var clientId = basic?.ClientId ?? bodyClientId;
        var secret = basic?.Secret ?? bodySecret;

        if (string.IsNullOrWhiteSpace(clientId))
        {
            return ClientAuthResult.Fail("invalid_client", "缺少客户端标识。", clientAuthenticationFailed: true);
        }

        var client = await clients.FindByClientIdAsync(clientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return ClientAuthResult.Fail("invalid_client", "客户端认证失败。", clientAuthenticationFailed: true);
        }

        if (OidcClientTypes.IsPublic(client.Type))
        {
            if (!string.IsNullOrEmpty(secret))
            {
                return ClientAuthResult.Fail("invalid_client", "公开客户端不能发送客户端密钥。", clientAuthenticationFailed: true);
            }

            return ClientAuthResult.Success(client);
        }

        if (string.IsNullOrEmpty(secret))
        {
            return ClientAuthResult.Fail("invalid_client", "客户端认证失败。", clientAuthenticationFailed: true);
        }

        var now = clock.UtcNow;
        var presentedHash = SecureTokens.Hash(secret);

        foreach (var stored in client.Secrets)
        {
            if (stored.RevokedAt is not null || (stored.ExpiresAt is not null && stored.ExpiresAt <= now))
            {
                continue;
            }

            if (SecureTokens.FixedTimeEquals(presentedHash, stored.SecretHash))
            {
                return ClientAuthResult.Success(client);
            }
        }

        return ClientAuthResult.Fail("invalid_client", "客户端认证失败。", clientAuthenticationFailed: true);
    }

    private static BasicCredentials? ReadBasic(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header)
            || !header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(header[6..].Trim()));
            var separator = raw.IndexOf(':');
            if (separator <= 0)
            {
                return null;
            }

            var clientId = WebUtility.UrlDecode(raw[..separator]);
            var secret = WebUtility.UrlDecode(raw[(separator + 1)..]);
            return string.IsNullOrEmpty(clientId) ? null : new BasicCredentials(clientId, secret);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private readonly record struct BasicCredentials(string ClientId, string Secret);
}

public sealed record ClientAuthResult(
    OidcClient? Client,
    string? Error,
    string? ErrorDescription,
    bool IsClientAuthenticationFailure)
{
    public static ClientAuthResult Success(OidcClient client)
        => new(client, null, null, false);

    public static ClientAuthResult Fail(
        string error,
        string description,
        bool clientAuthenticationFailed = false)
        => new(null, error, description, clientAuthenticationFailed);
}
