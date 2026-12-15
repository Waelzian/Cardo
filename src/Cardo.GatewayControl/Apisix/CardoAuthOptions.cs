namespace Cardo.GatewayControl.Apisix;

/// <summary>cardo-auth 编译参数；bearer 路由把 Redis、IdP resolve 与刷新策略写进插件配置。</summary>
public sealed class CardoAuthOptions
{
    public const string SectionName = "Gateway:CardoAuth";

    /// <summary>cardo-auth 插件声明版本；用于注册表默认值与兼容提示，不是运行时观测值。</summary>
    public string PluginVersion { get; set; } = "0.1";

    public CardoAuthRedisOptions Redis { get; set; } = new();

    /// <summary>
    /// IdP 内部 resolve 地址；容器内 APISIX 必须能访问。
    /// 不设默认值：回环地址在容器内指向 APISIX 自身，必须由部署显式提供。
    /// </summary>
    public string ResolveUrl { get; set; } = string.Empty;

    /// <summary>IdP 内部 API 服务令牌；与 Idp:InternalApiToken 一致。</summary>
    public string ServiceToken { get; set; } = string.Empty;

    /// <summary>JWT 到期前多少秒开始单飞续签。</summary>
    public int RefreshLeewaySeconds { get; set; } = 10;

    /// <summary>单飞锁 TTL。</summary>
    public int RefreshLockTtlMs { get; set; } = 3000;

    /// <summary>未抢到锁时等待并重读 Redis 的时间。</summary>
    public int RefreshWaitMs { get; set; } = 100;

    public int ResolveConnectTimeoutMs { get; set; } = 500;

    public int ResolveReadTimeoutMs { get; set; } = 1000;

    /// <summary>resolve 走 HTTPS 时是否校验证书；内网自签 CA 可按部署关闭。</summary>
    public bool ResolveTlsVerify { get; set; } = true;

    public int BreakerFailureThreshold { get; set; } = 5;

    public int BreakerOpenSeconds { get; set; } = 5;

    /// <summary>Redis 故障时每个网关实例的 resolve 兜底速率。</summary>
    public int FallbackRatePerGateway { get; set; } = 50;
}

public sealed class CardoAuthRedisOptions
{
    public string Host { get; set; } = "redis";

    /// <summary>控制面健康检查访问 Redis 的地址；为空时使用 Host（宿主与容器网络一致时）。</summary>
    public string HealthHost { get; set; } = string.Empty;

    public int Port { get; set; } = 6379;

    public int Database { get; set; }

    public string Password { get; set; } = string.Empty;

    public int ConnectTimeoutMs { get; set; } = 200;

    public int ReadTimeoutMs { get; set; } = 200;

    public string KeyPrefix { get; set; } = "cardo:tok:";
}
