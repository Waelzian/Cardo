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

public sealed record PanelTokenSet(
    string AccessToken,
    string? RefreshToken,
    string? IdToken,
    int ExpiresIn,
    string Scope);

public sealed record PanelIdTokenClaims(
    string Subject,
    string? UserName,
    string? Name,
    string? Email,
    DateTimeOffset AuthTime,
    IReadOnlyList<string> Amr);

public sealed record PanelIntrospection(
    bool Active,
    string? Subject,
    string? UserName,
    string? Name,
    string? Email,
    string? ClientId,
    string Scope,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? IssuedAt,
    DateTimeOffset? AuthTime,
    DateTimeOffset? ElevatedAt,
    string? ElevatedMethod,
    int StepUpWindowSeconds,
    bool MfaAvailable,
    IReadOnlyList<string> Amr,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

/// <summary>
/// 面板 OIDC 客户端：授权码 + PKCE 换码、刷新、introspection 与 ID Token 验签。
/// 所有请求由 Host 服务端发起，浏览器不接触客户端密钥或令牌。
/// </summary>
public sealed class PanelOidcClient(
    HttpClient http,
    IOptions<PanelOptions> panelOptions,
    IOptions<IdpConnectionOptions> idpOptions,
    IMemoryCache cache,
    ILogger<PanelOidcClient> logger)
{
    private const string JwksCacheKey = "cardo.panel.idp_jwks";
    private static readonly TimeSpan JwksCacheLifetime = TimeSpan.FromMinutes(10);

    private readonly PanelOptions _panel = panelOptions.Value;
    private readonly string _issuer = idpOptions.Value.NormalizedIssuer();

    public string Issuer => _issuer;

    public string BuildAuthorizeUrl(PanelOidcState state)
    {
        var query = new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = _panel.Oidc.ClientId,
            ["redirect_uri"] = _panel.Oidc.RedirectUri,
            ["scope"] = _panel.Oidc.Scope,
            ["state"] = state.State,
            ["nonce"] = state.Nonce,
            ["code_challenge"] = PanelOidcStateProtector.Challenge(state.CodeVerifier),
            ["code_challenge_method"] = "S256",
        };

        if (state.StepUp)
        {
            query["prompt"] = "login";
            query["max_age"] = "0";
        }
        else if (state.SelectAccount)
        {
            query["prompt"] = "select_account";
        }

        return _issuer + "/connect/authorize" + QueryString.Create(query);
    }

    /// <summary>登录前探测 IdP；失败时回到登录页，保留紧急登录入口。</summary>
    public async Task<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            using var request = new HttpRequestMessage(HttpMethod.Get, _issuer + "/health");
            using var response = await http.SendAsync(request, timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    public string BuildEndSessionUrl(string? idTokenHint)
    {
        var query = new Dictionary<string, string?>
        {
            ["post_logout_redirect_uri"] = _panel.Oidc.PostLogoutRedirectUri,
        };

        if (!string.IsNullOrWhiteSpace(idTokenHint))
        {
            query["id_token_hint"] = idTokenHint;
        }

        return _issuer + "/connect/endsession" + QueryString.Create(query);
    }

    public async Task<PanelTokenSet> ExchangeCodeAsync(
        string code,
        string codeVerifier,
        CancellationToken cancellationToken)
        => await RequestTokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = _panel.Oidc.RedirectUri,
                ["code_verifier"] = codeVerifier,
            },
            cancellationToken);

    public async Task<PanelTokenSet> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
        => await RequestTokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
            },
            cancellationToken);

    public async Task<PanelIntrospection> IntrospectAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _issuer + "/connect/introspect")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["token"] = accessToken,
                ["token_type_hint"] = "access_token",
            }),
        };
        AddClientAuthentication(request);

        using var response = await SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new BusinessErrorException(
                StatusCodes.Status502BadGateway,
                "idp_introspection_failed",
                "身份服务 introspection 失败。");
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var active = root.TryGetProperty("active", out var activeElement) && activeElement.GetBoolean();

        return new PanelIntrospection(
            active,
            GetString(root, "sub"),
            GetString(root, "username"),
            GetString(root, "name"),
            GetString(root, "email"),
            GetString(root, "client_id"),
            GetString(root, "scope") ?? string.Empty,
            GetEpoch(root, "exp"),
            GetEpoch(root, "iat"),
            GetEpoch(root, "auth_time"),
            GetEpoch(root, "elevated_at"),
            GetString(root, "elevated_method"),
            GetInt(root, "step_up_window_seconds", 900),
            GetBool(root, "mfa_available", false),
            GetStringArray(root, "amr"),
            GetStringArray(root, "roles"),
            GetStringArray(root, "permissions"));
    }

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

        using var request = new HttpRequestMessage(HttpMethod.Post, _issuer + "/connect/token")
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

            throw new BusinessErrorException(
                StatusCodes.Status502BadGateway,
                "idp_token_failed",
                $"身份服务令牌请求失败：{error ?? "unknown_error"}");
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

    private async Task<IReadOnlyList<SecurityKey>> GetSigningKeysAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(JwksCacheKey, out IReadOnlyList<SecurityKey>? cached) && cached is not null)
        {
            return cached;
        }

        string json;
        try
        {
            json = await http.GetStringAsync(_issuer + "/connect/jwks", cancellationToken);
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

        var keys = new JsonWebKeySet(json).GetSigningKeys().ToList();
        cache.Set(JwksCacheKey, keys, JwksCacheLifetime);
        return keys;
    }

    private static string? GetClaim(JsonWebToken token, string type)
        => token.Claims.FirstOrDefault(x => string.Equals(x.Type, type, StringComparison.Ordinal))?.Value;

    private static string? GetString(JsonElement root, string property)
        => root.TryGetProperty(property, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    private static string? ParseError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var error = GetString(root, "error");
            var description = GetString(root, "error_description");

            if (error is null)
            {
                return null;
            }

            return string.IsNullOrWhiteSpace(description) ? error : $"{error}: {description}";
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DateTimeOffset? GetEpoch(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var element)
            || element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt64(out var value)
            || value is < -62135596800 or > 253402300799)
        {
            return null;
        }

        return DateTimeOffset.FromUnixTimeSeconds(value);
    }

    private static int GetInt(JsonElement root, string property, int fallback)
        => root.TryGetProperty(property, out var element)
           && element.ValueKind == JsonValueKind.Number
           && element.TryGetInt32(out var value)
            ? value
            : fallback;

    private static bool GetBool(JsonElement root, string property, bool fallback)
        => root.TryGetProperty(property, out var element)
           && element.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? element.GetBoolean()
            : fallback;

    private static IReadOnlyList<string> GetStringArray(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return element.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString()!)
            .ToList();
    }

    private static IReadOnlyList<string> ParseAmr(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(value);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return document.RootElement.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString()!)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
