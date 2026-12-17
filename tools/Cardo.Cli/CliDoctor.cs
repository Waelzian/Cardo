using Cardo.Shared.Endpoints;

namespace Cardo.Cli;

/// <summary>
/// 部署前自检：配置是否齐全、令牌是否一致、地址是否自洽；可选在线校验 IdP discovery 与面板健康。
/// 不读取数据库，不修改任何状态。
/// </summary>
public static partial class CliDoctor
{
    public static async Task<int> RunAsync(CliOptions options)
    {
        var values = LoadValues(options.Get("file"));
        var failures = 0;

        Console.WriteLine("检查项                              结果   说明");
        Console.WriteLine("----------------------------------  -----  ------------------------------------------");

        var panelUrl = CheckOrigin(
            values,
            "Panel__PublicBaseUrl",
            requireHttps: options.Has("production"),
            optional: false,
            ref failures);
        var idpUrl = CheckOrigin(
            values,
            "Idp__Issuer",
            requireHttps: options.Has("production"),
            optional: false,
            ref failures);
        CheckOrigin(
            values,
            "Idp__InternalUrl",
            requireHttps: false,
            optional: true,
            ref failures);
        var resolveUrl = CheckUrl(values, "Gateway__CardoAuth__ResolveUrl", required: true, ref failures);
        var internalToken = CheckPresent(values, "Idp__InternalApiToken", 16, ref failures);
        var serviceToken = CheckPresent(values, "Gateway__CardoAuth__ServiceToken", 16, ref failures);
        CheckPresent(values, "Panel__Oidc__ClientId", 1, ref failures);
        CheckPresent(values, "Panel__Oidc__ClientSecret", 32, ref failures);
        CheckReverseProxy(values, ref failures);
        CheckConnectionString(values, "ConnectionStrings__Default", ref failures);
        CheckConnectionString(values, "ConnectionStrings__Idp", ref failures);
        CheckPresent(values, "Gateway__Apisix__AdminKey", 16, ref failures);
        CheckPresent(values, "Gateway__CardoAuth__Redis__Host", 1, ref failures);
        CheckPresent(values, "Gateway__CardoAuth__Redis__Password", 1, ref failures);
        CheckPresent(values, "Gateway__LogPipeline__Token", 16, ref failures);
        CheckPresent(values, "Observability__LogStore__BearerToken", 16, ref failures);
        CheckPresent(values, "Server__Telemetry__Observer__IngestToken", 16, ref failures);
        CheckPresent(values, "Server__Telemetry__Observer__QueryToken", 16, ref failures);

        if (internalToken is not null && serviceToken is not null)
        {
            var same = string.Equals(internalToken, serviceToken, StringComparison.Ordinal);
            Report(
                "ServiceToken == InternalApiToken",
                same,
                same ? "一致" : "Gateway__CardoAuth__ServiceToken 必须与 Idp__InternalApiToken 相同",
                ref failures);
        }

        if (resolveUrl is not null && CardoUrl.IsLoopback(resolveUrl) && !options.Has("allow-loopback-resolve"))
        {
            Report(
                "ResolveUrl 非回环",
                false,
                "容器内 APISIX 访问 127.0.0.1 会指向自身；改为容器可达的服务名，或加 --allow-loopback-resolve",
                ref failures);
        }

        if (options.Has("online"))
        {
            var (idpOk, idpDetail) = await CheckIdpDiscoveryAsync(idpUrl);
            Report("IdP discovery issuer", idpOk, idpDetail, ref failures);

            var (panelOk, panelDetail) = await CheckPanelHealthAsync(panelUrl);
            Report("面板 /health", panelOk, panelDetail, ref failures);
        }
        else
        {
            Report("在线检查", true, "未启用（加 --online）", ref failures);
        }

        Console.WriteLine();
        return failures == 0 ? 0 : 1;
    }
}
