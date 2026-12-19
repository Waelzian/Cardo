using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Cardo.Host.PanelAuth;

public sealed partial class PanelOidcClient
{
    public async Task<PanelIdTokenClaims> ValidateIdTokenAsync(
        string idToken,
        string expectedNonce,
        CancellationToken cancellationToken)
    {
        var keys = await GetSigningKeysAsync(cancellationToken);
        var handler = new JsonWebTokenHandler();
        var result = await handler.ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuer = _issuer,
            ValidAudience = _panel.Oidc.ClientId,
            IssuerSigningKeys = keys,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        });

        if (!result.IsValid)
        {
            throw new BusinessErrorException(
                StatusCodes.Status502BadGateway,
                "idp_id_token_invalid",
                "身份服务返回的 ID Token 校验失败。");
        }

        var token = result.SecurityToken as JsonWebToken ?? new JsonWebToken(idToken);
        var nonce = token.GetClaim("nonce")?.Value;
        if (!string.Equals(nonce, expectedNonce, StringComparison.Ordinal))
        {
            throw new BusinessErrorException(
                StatusCodes.Status502BadGateway,
                "idp_nonce_mismatch",
                "登录 nonce 不匹配，请重新登录。");
        }

        var authTime = token.GetClaim("auth_time")?.Value;
        var parsedAuthTime = long.TryParse(authTime, out var epoch)
            ? DateTimeOffset.FromUnixTimeSeconds(epoch)
            : DateTimeOffset.UtcNow;

        return new PanelIdTokenClaims(
            token.Subject ?? string.Empty,
            GetClaim(token, "preferred_username") ?? GetClaim(token, "username"),
            GetClaim(token, "name"),
            GetClaim(token, "email"),
            parsedAuthTime,
            ParseAmr(GetClaim(token, "amr")));
    }

    private async Task<PanelTokenSet> RequestTokenAsync(
        Dictionary<string, string> form,
        CancellationToken cancellationToken)
    {
        form["client_id"] = _panel.Oidc.ClientId;

        using var request = new HttpRequestMessage(HttpMethod.Post, _internalUrl + "/connect/token")
        {
            Content = new FormUrlEncodedContent(form),
        };
        AddClientAuthentication(request);

        using var response = await SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var error = ParseError(body);
            logger.LogWarning(
                "IdP token 请求失败：status={Status} error={Error}",
                (int)response.StatusCode,
                error);

            var transient = (int)response.StatusCode >= 500
                            || response.StatusCode is System.Net.HttpStatusCode.RequestTimeout
                                or System.Net.HttpStatusCode.TooManyRequests;

            if (transient)
            {
                throw new BusinessErrorException(
                    StatusCodes.Status503ServiceUnavailable,
                    "idp_unavailable",
                    "身份服务暂不可用。");
            }

            throw new BusinessErrorException(
                StatusCodes.Status400BadRequest,
                "idp_token_rejected",
                $"身份服务拒绝了令牌请求：{error ?? "unknown_error"}");
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        var accessToken = GetString(root, "access_token");
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new BusinessErrorException(
                StatusCodes.Status502BadGateway,
                "idp_token_missing",
                "身份服务未返回 access token。");
        }

        var expiresIn = root.TryGetProperty("expires_in", out var expiresElement)
                        && expiresElement.TryGetInt32(out var parsed)
            ? parsed
            : 900;

        return new PanelTokenSet(
            accessToken,
            GetString(root, "refresh_token"),
            GetString(root, "id_token"),
            expiresIn,
            GetString(root, "scope") ?? _panel.Oidc.Scope);
    }

    private void AddClientAuthentication(HttpRequestMessage request)
    {
        var credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{_panel.Oidc.ClientId}:{_panel.Oidc.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
    }

    /// <summary>IdP 不可达或超时统一转 503，避免面板会话查询挂到 HttpClient 默认超时。</summary>
    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await http.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(
                StatusCodes.Status503ServiceUnavailable,
                "idp_unavailable",
                "身份服务暂不可用。");
        }
        catch (HttpRequestException)
        {
            throw new BusinessErrorException(
                StatusCodes.Status503ServiceUnavailable,
                "idp_unavailable",
                "身份服务暂不可用。");
        }
    }
}
