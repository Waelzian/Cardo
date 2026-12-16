using Cardo.Platform.Http;

namespace Cardo.ServerControl.Infrastructure;

/// <summary>告警 webhook 目标校验：只允许 http/https，拒绝 localhost、环回、私有与保留地址。</summary>
public static class WebhookTargetPolicy
{
    public static bool IsLiteralAllowed(Uri uri) => SafeOutboundHttp.IsLiteralAllowed(uri);

    public static Task EnsureAllowedAsync(Uri uri, CancellationToken cancellationToken)
        => SafeOutboundHttp.EnsureAllowedAsync(uri, cancellationToken);
}
