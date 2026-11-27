using Cardo.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Platform;

/// <summary>
/// 平台初始化判定的唯一入口：初始化标记或已有用户都视为已初始化。
/// 两个条件必须在请求守卫、setup 状态与 complete 中保持一致。
/// </summary>
public interface IInitializationState
{
    Task<bool> IsInitializedAsync(CancellationToken cancellationToken);
}

public sealed class InitializationState(
    PlatformSettingsStore settings,
    CardoDbContext db) : IInitializationState
{
    public async Task<bool> IsInitializedAsync(CancellationToken cancellationToken)
        => await settings.IsInitializedAsync(cancellationToken)
           || await db.Users.AnyAsync(cancellationToken);
}
