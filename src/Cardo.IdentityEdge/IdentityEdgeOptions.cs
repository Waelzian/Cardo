namespace Cardo.IdentityEdge;

/// <summary>身份边缘的监听与缓存配置。</summary>
public sealed class IdentityEdgeOptions
{
    public const string SectionName = "IdentityEdge";

    public string ListenAddress { get; set; } = "localhost";

    public int ListenPort { get; set; } = 5081;

    /// <summary>路由策略缓存秒数；按 ADR-0018 不超过内部 JWT 寿命（默认 60 秒）。</summary>
    public int RoutePolicyCacheSeconds { get; set; } = 60;
}
