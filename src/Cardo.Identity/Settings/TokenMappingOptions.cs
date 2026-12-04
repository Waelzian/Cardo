namespace Cardo.Identity.Settings;

/// <summary>
/// IdP 写入、cardo-auth 读取的 opaque → 内部 JWT 映射配置。
/// 连接串为空时关闭映射写入；网关仍可通过 resolve 兜底，但热路径会退化为每请求调用 IdP。
/// </summary>
public sealed class TokenMappingOptions
{
    public const string SectionName = "TokenMapping";

    /// <summary>StackExchange.Redis 连接串，例如 redis:6379,password=***,abortConnect=false。</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>与 cardo-auth 插件配置保持一致；默认 cardo:tok:。</summary>
    public string KeyPrefix { get; set; } = "cardo:tok:";

    /// <summary>单次 Redis 操作最长等待；超时不阻塞登录/撤销，转为后台尽力完成。</summary>
    public int OperationTimeoutMs { get; set; } = 200;

    public bool Enabled => !string.IsNullOrWhiteSpace(ConnectionString);
}
