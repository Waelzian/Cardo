using Cardo.Identity.Models;
using Cardo.Identity.Services.Grants;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

public sealed record TokenEndpointResult(
    TokenResponse? Response,
    string? Error,
    string? ErrorDescription,
    int StatusCode)
{
    public static TokenEndpointResult Success(TokenResponse response)
        => new(response, null, null, 200);

    public static TokenEndpointResult Fail(string error, string? description, int statusCode = 400)
        => new(null, error, description, statusCode);
}

/// <summary>token 端点编排：解析表单、客户端认证、按 grant_type 分发。</summary>
public sealed class TokenEndpointService(
    ClientAuthenticator authenticator,
    AuthorizationCodeGrantHandler authorizationCode,
    RefreshTokenGrantHandler refreshToken,
    ClientCredentialsGrantHandler clientCredentials,
    DeviceCodeGrantHandler deviceCode,
    IdpAuditEventWriter audit,
    ILogger<TokenEndpointService> logger)
{
    private const int MaxBodyBytes = 16 * 1024;

    public async Task<TokenEndpointResult> HandleAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (request.ContentLength is > MaxBodyBytes)
        {
            return TokenEndpointResult.Fail("invalid_request", "请求体过大。");
        }

        if (!request.HasFormContentType)
        {
            return TokenEndpointResult.Fail(
                "invalid_request",
                "必须使用 application/x-www-form-urlencoded。");
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(cancellationToken);
        }
        catch (Exception)
        {
            return TokenEndpointResult.Fail("invalid_request", "无法解析请求体。");
        }

        var auth = await authenticator.AuthenticateAsync(request, form, cancellationToken);
        if (auth.Client is null)
        {
            return TokenEndpointResult.Fail(
                auth.Error ?? "invalid_client",
                auth.ErrorDescription,
                auth.IsClientAuthenticationFailure ? 401 : 400);
        }

        var grantType = form["grant_type"].ToString();
        if (string.IsNullOrWhiteSpace(grantType))
        {
            return TokenEndpointResult.Fail("invalid_request", "缺少 grant_type。");
        }

        try
        {
            var response = grantType switch
            {
                "authorization_code" => await authorizationCode.HandleAsync(
                    auth.Client,
                    form,
                    cancellationToken),
                "refresh_token" => await refreshToken.HandleAsync(
                    auth.Client,
                    form,
                    cancellationToken),
                "client_credentials" => await clientCredentials.HandleAsync(
                    auth.Client,
                    form,
                    cancellationToken),
                "urn:ietf:params:oauth:grant-type:device_code" => await deviceCode.HandleAsync(
                    auth.Client,
                    form,
                    cancellationToken),
                _ => throw new OidcTokenException("unsupported_grant_type", "不支持的 grant_type。"),
            };

            await audit.WriteAsync(
                "oidc.token.issued",
                null,
                auth.Client.ClientId,
                "oidc_client",
                auth.Client.ClientId,
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    grant_type = grantType,
                    scope = response.Scope,
                    has_refresh_token = response.RefreshToken is not null,
                }),
                null,
                cancellationToken);

            return TokenEndpointResult.Success(response);
        }
        catch (OidcTokenException ex)
        {
            await audit.WriteAsync(
                "oidc.token.denied",
                null,
                auth.Client.ClientId,
                "oidc_client",
                auth.Client.ClientId,
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    grant_type = grantType,
                    error = ex.Error,
                }),
                null,
                cancellationToken);

            return TokenEndpointResult.Fail(ex.Error, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "token 端点处理失败。");
            return TokenEndpointResult.Fail("server_error", "服务器暂时无法处理请求。", 500);
        }
    }
}
