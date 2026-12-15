using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Security;

/// <summary>
/// 入库前脱敏：把已知密钥值、cardo-auth 的 Redis 口令与 IdP 服务令牌
/// 从 Admin API 错误正文、异常消息中替换掉。只处理长度不少于 4 的值。
/// </summary>
public sealed class SecretScrubber(IOptions<CardoAuthOptions> cardoAuth)
{
    private const string Replacement = "***";

    public string? Scrub(string? text, IEnumerable<CompiledSecret>? secrets = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var result = text;
        var auth = cardoAuth.Value;

        foreach (var value in new[] { auth.Redis.Password, auth.ServiceToken })
        {
            if (!string.IsNullOrWhiteSpace(value) && value.Length >= 4)
            {
                result = result.Replace(value, Replacement, StringComparison.Ordinal);
            }
        }

        if (secrets is null)
        {
            return result;
        }

        foreach (var secret in secrets)
        {
            if (!string.IsNullOrWhiteSpace(secret.Value) && secret.Value.Length >= 4)
            {
                result = result.Replace(secret.Value, Replacement, StringComparison.Ordinal);
            }
        }

        return result;
    }

    public string? ScrubAndTruncate(string? text, IEnumerable<CompiledSecret>? secrets = null, int maxLength = 1000)
    {
        var scrubbed = Scrub(text, secrets);

        return scrubbed is not null && scrubbed.Length > maxLength
            ? scrubbed[..maxLength]
            : scrubbed;
    }

    /// <summary>直接按明文值脱敏（用于步骤密文解密后的补偿错误）。</summary>
    public string? ScrubValuesAndTruncate(
        string? text,
        IEnumerable<string?>? values,
        int maxLength = 1000)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var result = text;

        if (values is not null)
        {
            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value) && value.Length >= 4)
                {
                    result = result.Replace(value, Replacement, StringComparison.Ordinal);
                }
            }
        }

        return result.Length > maxLength ? result[..maxLength] : result;
    }
}
