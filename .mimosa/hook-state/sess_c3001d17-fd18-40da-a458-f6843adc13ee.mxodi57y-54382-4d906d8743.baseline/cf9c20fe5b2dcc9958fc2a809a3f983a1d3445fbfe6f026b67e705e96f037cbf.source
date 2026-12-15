namespace Cardo.Identity.Contracts;

public sealed record AccountSummaryResponse(
    Guid UserId,
    string UserName,
    string DisplayName,
    bool IsCurrent,
    bool RequiresReauth);

public sealed record AccountsResponse(
    IReadOnlyList<AccountSummaryResponse> Accounts,
    int MaxAccounts);

public sealed record AccountActivationResponse(SessionUserView User);

/// <summary>退出或移除账号后的活动账号；为 null 表示浏览器已无活动会话。</summary>
public sealed record AccountSessionResponse(SessionUserView? ActiveUser);
