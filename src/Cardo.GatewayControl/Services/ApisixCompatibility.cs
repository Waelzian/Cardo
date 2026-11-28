namespace Cardo.GatewayControl.Services;

/// <summary>
/// APISIX 版本兼容矩阵：3.21 为已验证基线；3.17 以下阻断；其他 3.x 给警告。
/// 只决定升级检查/预检的提示级别，不替代实时 schema 校验。
/// </summary>
public static class ApisixCompatibility
{
    public const string VerifiedVersion = "3.21";
    public const int MinimumMinor = 17;

    public static (string Verdict, string? Warning) Evaluate(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return ("warning", "未探测到 APISIX 版本。");
        }

        var parts = version.Split('.', StringSplitOptions.RemoveEmptyEntries);

        if (!int.TryParse(parts[0], out var major))
        {
            return ("warning", $"无法解析 APISIX 版本：{version}。");
        }

        if (major < 3)
        {
            return ("blocking", $"APISIX {version} 低于支持的最低版本 3.{MinimumMinor}。");
        }

        if (major > 3)
        {
            return ("warning", $"APISIX {version} 未在本版验证；请先在测试环境验证字段与插件差异。");
        }

        var minor = parts.Length > 1 && int.TryParse(parts[1], out var parsed) ? parsed : 0;

        if (minor < MinimumMinor)
        {
            return ("blocking", $"APISIX {version} 低于支持的最低版本 3.{MinimumMinor}。");
        }

        return minor == 21
            ? ("compatible", null)
            : ("warning", $"APISIX {version} 不是已验证的 {VerifiedVersion}.x；升级差异需人工确认。");
    }
}
