namespace Cardo.Platform;

/// <summary>
/// 控制面初始化判定的唯一入口。身份库初始化由 IdP 自己判定；
/// 控制面只看 platform.initialized_at，避免跨库读取用户表。
/// </summary>
public interface IInitializationState
{
    Task<bool> IsInitializedAsync(CancellationToken cancellationToken);
}

public sealed class InitializationState(PlatformSettingsStore settings) : IInitializationState
{
    public Task<bool> IsInitializedAsync(CancellationToken cancellationToken)
        => settings.IsInitializedAsync(cancellationToken);
}
