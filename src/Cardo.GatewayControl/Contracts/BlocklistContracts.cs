namespace Cardo.GatewayControl.Contracts;

/// <summary>一键拉黑请求：只接受单个 IP 字面量。</summary>
public sealed record AddBlocklistRequest(string Ip);

/// <summary>拉黑结果；配置保存后仍需发布才会在 APISIX 生效。</summary>
public sealed record BlocklistResult(
    bool Added,
    string Ip,
    int BlacklistCount,
    bool RequiresPublish);
