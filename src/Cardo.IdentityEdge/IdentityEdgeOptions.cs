namespace Cardo.IdentityEdge;

/// <summary>身份边缘的监听与缓存配置。</summary>
public sealed class IdentityEdgeOptions
{
    public const string SectionName = "IdentityEdge";

    public string ListenAddress { get; set; } = "localhost";

    public int ListenPort { get; set; } = 5081;

    /// <summary>路由策略缓存秒数；默认 10 秒且不超过内部 JWT 寿命（60 秒）。</summary>
    public int RoutePolicyCacheSeconds { get; set; } = 10;

    /// <summary>边缘共享密钥；APISIX forward-auth 通过 X-Cardo-Edge-Key 注入，必须由部署提供。</summary>
    public string EdgeSharedKey { get; set; } = string.Empty;
}
