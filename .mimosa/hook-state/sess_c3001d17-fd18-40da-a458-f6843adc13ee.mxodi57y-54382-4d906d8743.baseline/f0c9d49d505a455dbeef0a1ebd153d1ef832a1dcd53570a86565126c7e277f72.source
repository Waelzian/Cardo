using System.Text.Json.Serialization;

namespace Cardo.Identity.Models;

/// <summary>token 端点的标准错误。端点捕获后输出 OAuth 错误 JSON。</summary>
public sealed class OidcTokenException(string error, string description) : Exception(description)
{
    public string Error { get; } = error;
}

public sealed record TokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("scope")] string Scope,
    [property: JsonPropertyName("refresh_token")] string? RefreshToken,
    [property: JsonPropertyName("id_token")] string? IdToken);
