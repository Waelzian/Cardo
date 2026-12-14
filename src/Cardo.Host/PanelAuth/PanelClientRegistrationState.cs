namespace Cardo.Host.PanelAuth;

/// <summary>面板 OIDC 客户端同步状态；供宿主服务写入、健康检查读取。</summary>
public sealed class PanelClientRegistrationState
{
    private PanelClientRegistrationSnapshot _current =
        new(false, "尚未与控制面同步面板 OIDC 客户端。", null);

    public PanelClientRegistrationSnapshot Current => Volatile.Read(ref _current);

    public void SetSuccess()
        => Volatile.Write(
            ref _current,
            new PanelClientRegistrationSnapshot(true, "面板 OIDC 客户端已同步。", DateTimeOffset.UtcNow));

    public void SetFailure(string message)
        => Volatile.Write(
            ref _current,
            new PanelClientRegistrationSnapshot(false, message, DateTimeOffset.UtcNow));
}

public sealed record PanelClientRegistrationSnapshot(
    bool Healthy,
    string Message,
    DateTimeOffset? UpdatedAt);
