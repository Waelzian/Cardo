using System.Text.Json;
using Cardo.Shared.Endpoints;

namespace Cardo.Cli;

/// <summary>
/// 部署前自检：配置是否齐全、令牌是否一致、地址是否自洽；可选在线校验 IdP discovery 与面板健康。
/// 不读取数据库，不修改任何状态。
/// </summary>
public static class CliDoctor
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
        CheckPresent(values, "Gateway__LogPipeline__Password", 1, ref failures);
        CheckPresent(values, "Observability__LogStore__Password", 1, ref failures);
        CheckPresent(values, "Server__Telemetry__ClickHouse__Password", 1, ref failures);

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

    private static Dictionary<string, string> LoadValues(string? file)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && entry.Value is string value)
            {
                values[key] = value;
            }
        }

        if (string.IsNullOrWhiteSpace(file))
        {
            return values;
        }

        if (!File.Exists(file))
        {
            throw new CliUsageException($"找不到环境文件：{file}");
        }

        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var index = line.IndexOf('=');
            if (index <= 0)
            {
                continue;
            }

            var key = line[..index].Trim();
            var value = line[(index + 1)..].Trim();

            if (value.Length >= 2
                && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }

            values[key] = value;
        }

        return values;
    }

    private static string? CheckOrigin(
        IReadOnlyDictionary<string, string> values,
        string key,
        bool requireHttps,
        bool optional,
        ref int failures)
    {
        if (!values.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
        {
            Report(key, optional, optional ? "未配置（可选）" : "未配置", ref failures);
            return null;
        }

        try
        {
            var origin = CardoUrl.RequireOrigin(value, key, requireHttps);
            Report(key, true, origin, ref failures);
            return origin;
        }
        catch (InvalidOperationException ex)
        {
            Report(key, false, ex.Message, ref failures);
            return null;
        }
    }

    private static string? CheckUrl(
        IReadOnlyDictionary<string, string> values,
        string key,
        bool required,
        ref int failures)
    {
        if (!values.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
        {
            Report(key, !required, required ? "未配置" : "未配置（可选）", ref failures);
            return null;
        }

        var ok = CardoUrl.IsAbsoluteHttpUrl(value);
        Report(key, ok, ok ? value : "必须是绝对 http/https URL", ref failures);
        return ok ? value : null;
    }

    private static void CheckReverseProxy(
        IReadOnlyDictionary<string, string> values,
        ref int failures)
    {
        var mode = values.TryGetValue("ReverseProxy__Mode", out var value)
                   && !string.IsNullOrWhiteSpace(value)
            ? value.Trim().ToLowerInvariant()
            : "none";

        if (mode == "none")
        {
            Report(
                "ReverseProxy:Mode",
                true,
                "none（直连模式；如经反向代理，必须设为 trusted 并配置 KnownProxies/KnownIPNetworks，否则审计 IP/限流/内网判断不可靠）",
                ref failures);
            return;
        }

        if (mode != "trusted")
        {
            Report("ReverseProxy:Mode", false, "只能是 none 或 trusted", ref failures);
            return;
        }

        var hasProxies = values.TryGetValue("ReverseProxy__KnownProxies", out var proxies)
                         && !string.IsNullOrWhiteSpace(proxies);
        var hasNetworks = values.TryGetValue("ReverseProxy__KnownIPNetworks", out var networks)
                          && !string.IsNullOrWhiteSpace(networks);

        Report(
            "ReverseProxy:Mode",
            hasProxies || hasNetworks,
            hasProxies || hasNetworks
                ? "trusted（已配置可信代理）"
                : "trusted 但缺少 KnownProxies 或 KnownIPNetworks",
            ref failures);
    }

    private static void CheckConnectionString(
        IReadOnlyDictionary<string, string> values,
        string key,
        ref int failures)
    {
        if (!values.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
        {
            Report(key, false, "未配置", ref failures);
            return;
        }

        var hasPassword = value.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Any(parts => parts.Length == 2
                          && parts[0].Trim().Equals("Password", StringComparison.OrdinalIgnoreCase)
                          && !string.IsNullOrWhiteSpace(parts[1]));
        Report(key, hasPassword, hasPassword ? "已配置（含口令）" : "缺少 Password 参数", ref failures);
    }

    private static string? CheckPresent(
        IReadOnlyDictionary<string, string> values,
        string key,
        int minLength,
        ref int failures)
    {
        if (!values.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
        {
            Report(key, false, "未配置", ref failures);
            return null;
        }

        var ok = value.Length >= minLength;
        Report(
            key,
            ok,
            ok ? $"已配置（{value.Length} 字符）" : $"长度不足 {minLength} 字符",
            ref failures);
        return ok ? value : null;
    }

    private static async Task<(bool Ok, string Detail)> CheckIdpDiscoveryAsync(string? idpUrl)
    {
        if (idpUrl is null)
        {
            return (false, "Idp__Issuer 未配置");
        }

        var url = CardoUrl.Combine(idpUrl, "/.well-known/openid-configuration");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var body = await client.GetStringAsync(url);
            using var document = JsonDocument.Parse(body);
            var issuer = document.RootElement.TryGetProperty("issuer", out var node)
                ? node.GetString()
                : null;
            var ok = string.Equals(issuer, idpUrl, StringComparison.Ordinal);

            return (
                ok,
                ok ? issuer! : $"discovery issuer={issuer ?? "(missing)"}，配置={idpUrl}");
        }
        catch (Exception ex)
        {
            return (false, ex is OperationCanceledException ? "请求超时" : ex.Message);
        }
    }

    private static async Task<(bool Ok, string Detail)> CheckPanelHealthAsync(string? panelUrl)
    {
        if (panelUrl is null)
        {
            return (false, "Panel__PublicBaseUrl 未配置");
        }

        var url = CardoUrl.Combine(panelUrl, "/health");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            using var response = await client.GetAsync(url);
            var body = await response.Content.ReadAsStringAsync();
            var ok = response.IsSuccessStatusCode;

            return (
                ok,
                ok ? "healthy" : $"HTTP {(int)response.StatusCode}：{Trim(body)}");
        }
        catch (Exception ex)
        {
            return (false, ex is OperationCanceledException ? "请求超时" : ex.Message);
        }
    }

    private static string Trim(string value)
        => value.Length <= 200 ? value.ReplaceLineEndings(" ") : value[..200].ReplaceLineEndings(" ");

    private static void Report(string name, bool ok, string detail, ref int failures)
    {
        if (!ok)
        {
            failures++;
        }

        Console.WriteLine($"{name,-34}  {(ok ? "ok" : "FAIL"),-5}  {detail}");
    }
}
