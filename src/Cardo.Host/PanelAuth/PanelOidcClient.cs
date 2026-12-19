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
    bool MfaSatisfied,
    bool MfaRequired,
    IReadOnlyList<string> MfaStrengthMethods,
    IReadOnlyList<string> Amr,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

/// <summary>
/// 面板 OIDC 客户端：授权码 + PKCE 换码、刷新、introspection 与 ID Token 验签。
/// 所有请求由 Host 服务端发起，浏览器不接触客户端密钥或令牌。
/// </summary>
public sealed partial class PanelOidcClient(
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
    private readonly string _internalUrl = idpOptions.Value.NormalizedInternalUrl();

    public string Issuer => _issuer;

    public string BuildAuthorizeUrl(PanelOidcState state)
    {
        var query = new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = _panel.Oidc.ClientId,
            ["redirect_uri"] = _panel.RedirectUri(),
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
            using var request = new HttpRequestMessage(HttpMethod.Get, _internalUrl + "/health");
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
            ["post_logout_redirect_uri"] = _panel.PostLogoutRedirectUri(),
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
                ["redirect_uri"] = _panel.RedirectUri(),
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
        using var request = new HttpRequestMessage(HttpMethod.Post, _internalUrl + "/connect/introspect")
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
            GetBool(root, "mfa_satisfied", false),
            GetBool(root, "mfa_required", false),
            GetStringArray(root, "mfa_strength_methods"),
            GetStringArray(root, "amr"),
            GetStringArray(root, "roles"),
            GetStringArray(root, "permissions"));
    }
}
