using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>注册表输入校验与默认值；创建与修改注册信息共用，避免两处漂移。</summary>
public static class GatewayRegistryRules
{
    public static string RequireKind(string? value)
    {
        var kind = string.IsNullOrWhiteSpace(value)
            ? GatewayKinds.Managed
            : value.Trim().ToLowerInvariant();

        if (!GatewayKinds.IsValid(kind))
        {
            throw BusinessErrorException.Invalid(
                "invalid_kind",
                "网关类型只能是 managed 或 external。");
        }

        return kind;
    }

    public static string? NormalizeCardoAuthVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();

        if (text.Length > 50)
        {
            throw BusinessErrorException.Invalid(
                "invalid_cardo_auth_version",
                "cardo-auth 声明版本最长 50 个字符。");
        }

        return text;
    }

    public static bool DefaultCertificatePush(string kind)
        => kind == GatewayKinds.Managed;

    public static string? DefaultCardoAuthVersion(string kind, CardoAuthOptions options)
        => kind == GatewayKinds.Managed ? options.PluginVersion : null;
}
