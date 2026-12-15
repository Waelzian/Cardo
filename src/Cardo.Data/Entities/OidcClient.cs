namespace Cardo.Data.Entities;

public static class OidcClientTypes
{
    public const string Web = "web";
    public const string Spa = "spa";
    public const string Native = "native";
    public const string Device = "device";
    public const string Service = "service";

    public static bool IsValid(string type) => type is Web or Spa or Native or Device or Service;

    public static bool IsPublic(string type) => type is Spa or Native or Device;

    /// <summary>需要并持有 client secret 的类型。spa/native/device 是公开客户端。</summary>
    public static bool IsConfidential(string type) => type is Web or Service;

    public static bool AllowsAuthorizationCode(string type) => type is Web or Spa or Native;

    public static bool AllowsRefreshToken(string type) => type is Web or Spa or Native or Device;

    public static bool AllowsDeviceCode(string type) => type is Device;

    public static bool AllowsClientCredentials(string type) => type is Service;

    public static IReadOnlyList<string> GrantTypes(string type) => type switch
    {
        Web or Spa or Native => ["authorization_code", "refresh_token"],
        Device => ["urn:ietf:params:oauth:grant-type:device_code", "refresh_token"],
        Service => ["client_credentials"],
        _ => [],
    };
}

public static class OidcConsentModes
{
    /// <summary>用户首次授权时显示同意页。</summary>
    public const string User = "user";

    /// <summary>管理员预授权，普通 Scope 不显示同意页；offline_access 仍需用户确认。</summary>
    public const string Preauthorized = "preauthorized";

    public static bool IsValid(string mode) => mode is User or Preauthorized;
}

/// <summary>同意行的来源。offline_access 永远记为用户同意，即使客户端是预授权。</summary>
public static class OidcConsentSources
{
    public const string User = "user";

    public const string Preauthorized = "preauthorized";
}

public static class OidcRedirectUriKinds
{
    public const string Redirect = "redirect";
    public const string PostLogout = "post_logout";

    public static bool IsValid(string kind) => kind is Redirect or PostLogout;
}

/// <summary>OIDC 客户端。客户端类型决定可用的授权模式，避免配置出互相矛盾的组合。</summary>
public sealed class OidcClient
{
    public Guid Id { get; set; }

    /// <summary>对外的 client_id，唯一且不可变。</summary>
    public string ClientId { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>取值见 <see cref="OidcClientTypes"/>。</summary>
    public string Type { get; set; } = OidcClientTypes.Web;

    public bool Enabled { get; set; } = true;

    /// <summary>系统资产（例如首方面板客户端）：拒绝通过客户端管理 API 修改、删除或轮换密钥。</summary>
    public bool IsSystem { get; set; }

    /// <summary>取值见 <see cref="OidcConsentModes"/>。</summary>
    public string ConsentMode { get; set; } = OidcConsentModes.User;

    public bool AllowOfflineAccess { get; set; } = true;

    /// <summary>覆盖平台默认值，不得超过平台上限。null 表示使用平台默认。</summary>
    public int? AccessTokenLifetimeSeconds { get; set; }

    public int? IdTokenLifetimeSeconds { get; set; }

    public int? RefreshTokenLifetimeDays { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<OidcClientRedirectUri> RedirectUris { get; set; } = [];

    public ICollection<OidcClientSecret> Secrets { get; set; } = [];

    public ICollection<OidcClientAllowedResource> AllowedResources { get; set; } = [];

    public ICollection<OidcClientAllowedScope> AllowedScopes { get; set; } = [];
}

public sealed class OidcClientRedirectUri
{
    public Guid Id { get; set; }

    public Guid ClientId { get; set; }

    public string Uri { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="OidcRedirectUriKinds"/>。</summary>
    public string Kind { get; set; } = OidcRedirectUriKinds.Redirect;

    public DateTimeOffset CreatedAt { get; set; }

    public OidcClient? Client { get; set; }
}

/// <summary>客户端密钥只存哈希与提示前缀，明文仅在创建时返回一次。</summary>
public sealed class OidcClientSecret
{
    public Guid Id { get; set; }

    public Guid ClientId { get; set; }

    public string SecretHash { get; set; } = string.Empty;

    public string Hint { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public OidcClient? Client { get; set; }
}

public sealed class OidcClientAllowedResource
{
    public Guid ClientId { get; set; }

    public Guid ResourceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public OidcClient? Client { get; set; }

    public OidcResource? Resource { get; set; }
}

public sealed class OidcClientAllowedScope
{
    public Guid ClientId { get; set; }

    public Guid ScopeId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public OidcClient? Client { get; set; }

    public OidcScope? Scope { get; set; }
}

/// <summary>业务资源。标识符固定为 urn:cardo:resource:&lt;slug&gt;，令牌 aud 使用该值。</summary>
public sealed class OidcResource
{
    public Guid Id { get; set; }

    public string Identifier { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool Enabled { get; set; } = true;

    public int? AccessTokenLifetimeSeconds { get; set; }

    /// <summary>允许向该资源烘焙 email / email_verified 声明。默认关闭。</summary>
    public bool IncludeEmailClaim { get; set; }

    /// <summary>允许向该资源烘焙 groups 声明。默认关闭。</summary>
    public bool IncludeGroupsClaim { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<OidcScope> Scopes { get; set; } = [];
}

/// <summary>Scope 名全局唯一。resource_id 为空表示平台内置 Scope。</summary>
public sealed class OidcScope
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public Guid? ResourceId { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsBuiltin { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public OidcResource? Resource { get; set; }
}

/// <summary>用户同意记录。只为用户实际授予的 Scope 写行；预授权不写普通 Scope 行。</summary>
public sealed class OidcConsent
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid ClientId { get; set; }

    public Guid? ResourceId { get; set; }

    public string ScopeName { get; set; } = string.Empty;

    /// <summary>来源：用户同意或管理员预授权。取值见 <see cref="OidcConsentSources"/>。</summary>
    public string Source { get; set; } = OidcConsentSources.User;

    public DateTimeOffset GrantedAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public User? User { get; set; }

    public OidcClient? Client { get; set; }

    public OidcResource? Resource { get; set; }
}

public static class OidcSigningKeyStatuses
{
    public const string Active = "active";
    public const string Retiring = "retiring";
    public const string Retired = "retired";
}

/// <summary>ID Token / id_token_hint 验签密钥。私钥用 Data Protection 加密后存储。</summary>
public sealed class OidcSigningKey
{
    public Guid Id { get; set; }

    public string Kid { get; set; } = string.Empty;

    public string Alg { get; set; } = "RS256";

    /// <summary>公钥 JWK 的 JSON。</summary>
    public string PublicJwk { get; set; } = string.Empty;

    public string PrivateKeyProtected { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="OidcSigningKeyStatuses"/>。</summary>
    public string Status { get; set; } = OidcSigningKeyStatuses.Active;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ActivatedAt { get; set; }

    public DateTimeOffset? RetireAt { get; set; }

    public DateTimeOffset? RetiredAt { get; set; }
}
