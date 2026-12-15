namespace Cardo.Identity.Contracts;

/// <summary>
/// 控制面板 OIDC 客户端的注册信息。由 Control Plane 在初始化与启动时提交，
/// IdP 只保存密钥哈希与回调列表，不再从自身配置读取面板地址。
/// </summary>
public sealed record PanelClientRegistration(
    string ClientId,
    string ClientSecret,
    string PublicBaseUrl);

public sealed record PanelClientSyncResponse(
    string ClientId,
    bool Created,
    bool SecretMatched,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris);
