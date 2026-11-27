namespace Cardo.GatewayControl.Apisix;

/// <summary>本地默认 APISIX 连接参数。M2 起部署凭据存数据库，这里只用于本地默认探测。</summary>
public sealed class ApisixOptions
{
    public const string SectionName = "Gateway:Apisix";

    /// <summary>Admin API 根地址，例如 http://127.0.0.1:9180。</summary>
    public string AdminUrl { get; set; } = "http://127.0.0.1:9180";

    /// <summary>Admin API 密钥，请求时放入 X-API-KEY。</summary>
    public string AdminKey { get; set; } = string.Empty;

    /// <summary>单次 Admin API 调用超时。</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}

/// <summary>身份边缘 forward-auth 地址与共享密钥；编译 bearer 路由时写入 APISIX 插件配置。</summary>
public sealed class IdentityEdgeOptions
{
    public const string SectionName = "Gateway:IdentityEdge";

    public string AuthorizeUrl { get; set; } = "http://cardo-identity-edge:5081/internal/authorize";

    /// <summary>APISIX 调用边缘时注入的共享密钥；必须由部署注入，为空时 bearer 路由编译阻断。</summary>
    public string EdgeSharedKey { get; set; } = string.Empty;
}
