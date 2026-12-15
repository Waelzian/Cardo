using System.Text.Json.Serialization;

namespace Cardo.Identity.Contracts;

/// <summary>cardo-auth 的令牌解析请求；只传哈希，不传 opaque 明文。</summary>
public sealed record TokenResolveRequest(
    [property: JsonPropertyName("token_hash")] string? TokenHash,
    [property: JsonPropertyName("force_refresh")] bool ForceRefresh,
    [property: JsonPropertyName("ver")] int? Ver);

/// <summary>
/// 内部 resolve 响应。标准 /connect/introspect 不返回 internal_jwt；
/// 该端点只对网关服务身份开放。
/// </summary>
public sealed record TokenResolveResponse(
    [property: JsonPropertyName("active")] bool Active,
    [property: JsonPropertyName("internal_jwt")] string InternalJwt,
    [property: JsonPropertyName("jwt_exp")] long JwtExp,
    [property: JsonPropertyName("opaque_exp")] long OpaqueExp,
    [property: JsonPropertyName("sub")] string Sub,
    [property: JsonPropertyName("client_id")] string ClientId,
    [property: JsonPropertyName("resource")] string Resource,
    [property: JsonPropertyName("scope")] string Scope,
    [property: JsonPropertyName("sid")] string? Sid,
    [property: JsonPropertyName("ver")] int Ver,
    [property: JsonPropertyName("elevated_at")] long? ElevatedAt,
    [property: JsonPropertyName("mfa_available")] bool MfaAvailable);
