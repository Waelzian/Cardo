using System.Globalization;

namespace Cardo.Observability.GatewayMetrics;

public sealed record GatewayCounters(
    double Requests,
    double Allowed,
    double Denied,
    IReadOnlyDictionary<string, double> Reasons,
    double RefreshOk,
    double RefreshFail,
    double RefreshLocked,
    double BreakerOpen,
    double MappingWriteFailed);

public static class PrometheusGatewayParser
{
    /// <summary>
    /// 解析 APISIX Prometheus 文本。返回 false 表示响应不像指标数据（空响应、HTML 错误页等），
    /// 调用方必须保留上一次基线，不能把全 0 当成真实计数器重置。
    /// </summary>
    public static bool TryParse(string body, out GatewayCounters counters)
    {
        double requests = 0;
        double allowed = 0;
        double denied = 0;
        double refreshOk = 0;
        double refreshFail = 0;
        double refreshLocked = 0;
        double breakerOpen = 0;
        double mappingWriteFailed = 0;
        var reasons = new Dictionary<string, double>(StringComparer.Ordinal);
        var sawMetric = false;
        var sawType = false;

        foreach (var rawLine in body.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] == '#')
            {
                sawType |= line.StartsWith("# TYPE ", StringComparison.Ordinal);
                continue;
            }

            if (!TryParseSample(line, out var name, out var labels, out var value))
            {
                continue;
            }

            sawMetric = true;

            switch (name)
            {
                case "apisix_cardo_auth_requests_total":
                    requests += value;
                    if (labels.GetValueOrDefault("result") == "allow")
                    {
                        allowed += value;
                    }
                    else if (labels.GetValueOrDefault("result") == "deny")
                    {
                        denied += value;
                    }

                    var reason = labels.GetValueOrDefault("reason");
                    if (!string.IsNullOrWhiteSpace(reason))
                    {
                        reasons[reason] = reasons.GetValueOrDefault(reason) + value;
                    }

                    break;

                case "apisix_cardo_auth_refresh_total":
                    var refreshResult = labels.GetValueOrDefault("result");
                    if (refreshResult == "ok")
                    {
                        refreshOk += value;
                    }
                    else if (refreshResult == "locked")
                    {
                        refreshLocked += value;
                    }
                    else
                    {
                        refreshFail += value;
                    }

                    break;

                case "apisix_cardo_auth_breaker_open_total":
                    breakerOpen += value;
                    break;

                case "apisix_cardo_auth_mapping_write_failed_total":
                    mappingWriteFailed += value;
                    break;
            }
        }

        counters = new GatewayCounters(
            requests,
            allowed,
            denied,
            reasons,
            refreshOk,
            refreshFail,
            refreshLocked,
            breakerOpen,
            mappingWriteFailed);

        return sawMetric || sawType;
    }

    /// <summary>
    /// Prometheus 行格式为 <c>name{labels} value [timestamp]</c> 或 <c>name value [timestamp]</c>。
    /// 只取紧跟样本后的数值字段，忽略可选时间戳；标签值内的空格不影响解析。
    /// </summary>
    private static bool TryParseSample(
        string line,
        out string name,
        out Dictionary<string, string> labels,
        out double value)
    {
        name = string.Empty;
        labels = new Dictionary<string, string>(StringComparer.Ordinal);
        value = 0;

        var brace = line.IndexOf('{');

        if (brace >= 0)
        {
            var close = line.LastIndexOf('}');
            if (close <= brace)
            {
                return false;
            }

            name = line[..brace];
            labels = ParseLabels(line[(brace + 1)..close]);

            var rest = line[(close + 1)..].TrimStart();
            if (rest.Length == 0)
            {
                return false;
            }

            var end = rest.IndexOf(' ');
            var token = end < 0 ? rest : rest[..end];
            return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 2)
        {
            return false;
        }

        name = fields[0];
        return double.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static Dictionary<string, string> ParseLabels(string input)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        var index = 0;

        while (index < input.Length)
        {
            var equals = input.IndexOf('=', index);
            if (equals < 0)
            {
                break;
            }

            var key = input[index..equals].Trim();
            var quoteStart = input.IndexOf('"', equals + 1);
            if (quoteStart < 0)
            {
                break;
            }

            var builder = new System.Text.StringBuilder();
            var cursor = quoteStart + 1;
            var closed = false;

            while (cursor < input.Length)
            {
                var ch = input[cursor];

                if (ch == '\\' && cursor + 1 < input.Length)
                {
                    builder.Append(input[cursor + 1]);
                    cursor += 2;
                    continue;
                }

                if (ch == '"')
                {
                    closed = true;
                    cursor++;
                    break;
                }

                builder.Append(ch);
                cursor++;
            }

            if (!closed)
            {
                break;
            }

            labels[key] = builder.ToString();

            var comma = input.IndexOf(',', cursor);
            if (comma < 0)
            {
                break;
            }

            index = comma + 1;
        }

        return labels;
    }
}
