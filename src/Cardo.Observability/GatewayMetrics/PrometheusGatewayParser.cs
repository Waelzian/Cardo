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
    public static GatewayCounters Parse(string body)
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

        foreach (var rawLine in body.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var separator = line.LastIndexOf(' ');
            if (separator <= 0
                || !double.TryParse(
                    line[(separator + 1)..],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var value))
            {
                continue;
            }

            var sample = line[..separator];
            var brace = sample.IndexOf('{');
            var name = brace >= 0 ? sample[..brace] : sample;
            var labels = brace >= 0
                ? ParseLabels(sample[(brace + 1)..].TrimEnd('}'))
                : new Dictionary<string, string>(StringComparer.Ordinal);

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

        return new GatewayCounters(
            requests,
            allowed,
            denied,
            reasons,
            refreshOk,
            refreshFail,
            refreshLocked,
            breakerOpen,
            mappingWriteFailed);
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
