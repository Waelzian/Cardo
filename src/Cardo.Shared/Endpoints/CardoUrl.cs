namespace Cardo.Shared.Endpoints;

/// <summary>
/// 地址契约的唯一实现：对外基址只允许是纯 origin，路径一律由这里拼接。
/// 业务代码不得再写 localhost/端口默认值或手工 TrimEnd('/')。
/// </summary>
public static class CardoUrl
{
    /// <summary>校验并规范化为纯 origin（scheme://host[:port]）；失败时抛出带配置键的异常。</summary>
    public static string RequireOrigin(string? value, string key, bool requireHttps = false)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                $"{key} 未配置或不是合法的 http/https origin；进程拒绝启动。");
        }

        if (uri.AbsolutePath is not ("" or "/")
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException(
                $"{key} 必须是纯 origin，不能包含路径、查询或片段。");
        }

        if (requireHttps && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException(
                $"{key} 在非 Development 环境必须是 https origin。");
        }

        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }

    /// <summary>把路径拼到 origin 上；path 可以带或不带前导斜杠。</summary>
    public static string Combine(string origin, string path)
    {
        if (string.IsNullOrWhiteSpace(origin))
        {
            throw new ArgumentException("origin 不能为空。", nameof(origin));
        }

        return origin.TrimEnd('/') + "/" + path.TrimStart('/');
    }

    /// <summary>可选地址：为空返回 null，非空则必须是合法 origin。</summary>
    public static string? OptionalOrigin(string? value, string key, bool requireHttps = false)
        => string.IsNullOrWhiteSpace(value) ? null : RequireOrigin(value, key, requireHttps);

    /// <summary>主机是否是回环（localhost/127.0.0.1/::1）。用于网关 resolve 地址预检。</summary>
    public static bool IsLoopback(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback;

    public static bool IsAbsoluteHttpUrl(string? value)
        => Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
           && uri.Scheme is "http" or "https";
}
