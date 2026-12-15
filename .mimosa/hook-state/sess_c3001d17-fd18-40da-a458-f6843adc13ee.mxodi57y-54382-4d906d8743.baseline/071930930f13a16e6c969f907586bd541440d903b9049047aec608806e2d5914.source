using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.Platform.Health;

/// <summary>统一给健康检查结果附加 machine-readable code 与 remediation。</summary>
public static class HealthCheckData
{
    public static IReadOnlyDictionary<string, object> Create(string code, string remediation)
        => new Dictionary<string, object>
        {
            ["code"] = code,
            ["remediation"] = remediation,
        };

    public static HealthCheckResult Unhealthy(
        string description,
        string code,
        string remediation)
        => HealthCheckResult.Unhealthy(description, data: Create(code, remediation));

    public static HealthCheckResult Degraded(
        string description,
        string code,
        string remediation)
        => HealthCheckResult.Degraded(description, data: Create(code, remediation));
}
