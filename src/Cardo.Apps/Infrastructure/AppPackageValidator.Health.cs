namespace Cardo.Apps.Infrastructure;

public sealed partial class AppPackageValidator
{
    private static void ValidateHealth(
        AppManifestHealthCheck? health,
        string prefix,
        string runtime,
        Dictionary<string, string[]> errors)
    {
        if (health is null)
        {
            return;
        }

        var type = string.IsNullOrWhiteSpace(health.Type) ? "command" : health.Type;
        switch (type)
        {
            case "command":
                if (health.Command.Count == 0)
                {
                    Add(errors, $"{prefix}.healthCheck.command", "command 类型的健康检查必须提供命令。");
                }

                break;

            case "http":
                if (string.IsNullOrWhiteSpace(health.Url)
                    || (!health.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                        && !health.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    Add(errors, $"{prefix}.healthCheck.url", "http 探针必须提供 http(s) 地址。");
                }

                break;

            case "tcp":
                if (health.Port is null or < 1 or > 65535)
                {
                    Add(errors, $"{prefix}.healthCheck.port", "tcp 探针端口必须在 1-65535。");
                }

                break;

            default:
                Add(errors, $"{prefix}.healthCheck.type", "健康检查类型只能是 command / http / tcp。");
                break;
        }

        if (health.IntervalSeconds is < 1 or > 3600
            || health.TimeoutSeconds is < 1 or > 300
            || health.Retries is < 1 or > 20
            || health.StartPeriodSeconds is < 0 or > 3600)
        {
            Add(errors, $"{prefix}.healthCheck", "健康检查时间与重试次数超出允许范围。");
        }
    }
}
