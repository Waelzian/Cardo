using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Certificates.Contracts;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Security;
using Cardo.Certificates.Security.Dns;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Certificates.Services;

public sealed partial class CertificateIssuerService
{
    /// <summary>改绑前验证域名能在该签发配置的 DNS provider 下解析到 zone；5 秒超时。</summary>
    public async Task EnsureDomainsResolvableAsync(
        CertificateIssuer issuer,
        IReadOnlyList<string> domains,
        CancellationToken cancellationToken)
    {
        if (domains.Count == 0)
        {
            return;
        }

        var credentials = ReadCredentials(issuer);
        var provider = dnsProviders.Resolve(issuer.Provider);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        foreach (var domain in domains)
        {
            try
            {
                await provider.ResolveZoneAsync(credentials, domain, timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw BusinessErrorException.Conflict(
                    "issuer_domain_unresolved",
                    $"签发配置解析 {domain} 超时，未改绑。");
            }
            catch (BusinessErrorException ex)
            {
                throw BusinessErrorException.Conflict(
                    "issuer_domain_unresolved",
                    $"签发配置无法解析 {domain}：{ex.Message}");
            }
            catch (HttpRequestException ex)
            {
                throw BusinessErrorException.Conflict(
                    "issuer_domain_unresolved",
                    $"签发配置解析 {domain} 失败：{ex.Message}");
            }
        }
    }

    private static IssuerValues Validate(CertificateIssuerUpsertRequest request, bool isCreate)
    {
        var name = CertificateValidation.RequiredText(request.Name, 100, "签发配置名称");
        var provider = request.Provider?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!CertificateIssuerProviders.IsValid(provider))
        {
            throw BusinessErrorException.Invalid("invalid_provider", "DNS 提供商只能是 cloudflare 或 aliyun。");
        }

        var directory = NormalizeDirectory(request.AcmeDirectory);

        var email = CertificateValidation.RequiredText(request.AccountEmail, 255, "账户邮箱");

        if (!email.Contains('@', StringComparison.Ordinal) || email.StartsWith('@') || email.EndsWith('@'))
        {
            throw BusinessErrorException.Invalid("invalid_email", "账户邮箱格式不合法。");
        }

        if (request.RenewalLeadDays is < 7 or > 60)
        {
            throw BusinessErrorException.Invalid("invalid_renewal_lead", "续期提前天数需在 7 到 60 天之间。");
        }

        JsonObject? credentials = null;

        if (request.ProviderCredentials is { Count: > 0 } provided)
        {
            credentials = (JsonObject)provided.DeepClone();
            ValidateCredentials(provider, credentials);
        }
        else if (isCreate)
        {
            throw BusinessErrorException.Invalid("missing_provider_credentials", "新建签发配置必须填写 DNS 凭据。");
        }

        return new IssuerValues(
            name,
            provider,
            directory,
            email,
            request.RenewalLeadDays,
            credentials);
    }

    private static string NormalizeDirectory(string? value)
    {
        var directory = value?.Trim() ?? string.Empty;

        if (directory.Length is 0 or > 255 || directory.Any(char.IsControl))
        {
            throw InvalidDirectory();
        }

        var lower = directory.ToLowerInvariant();

        if (lower == AcmeDirectories.LetsEncryptStaging || lower == AcmeDirectories.LetsEncryptProduction)
        {
            return lower;
        }

        if (!Uri.TryCreate(directory, UriKind.Absolute, out var uri)
            || string.IsNullOrWhiteSpace(uri.Host)
            || uri.UserInfo.Length > 0
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw InvalidDirectory();
        }

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            return directory;
        }

        if (uri.Scheme == Uri.UriSchemeHttp && IsLocalOrPrivateHost(uri.Host))
        {
            return directory;
        }

        throw InvalidDirectory();
    }

    private static bool IsLocalOrPrivateHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
            || !host.Contains('.', StringComparison.Ordinal))
        {
            return true;
        }

        if (!IPAddress.TryParse(host.Trim('[', ']'), out var address))
        {
            return false;
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                   || bytes[0] == 127
                   || (bytes[0] == 169 && bytes[1] == 254)
                   || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                   || (bytes[0] == 192 && bytes[1] == 168);
        }

        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal;
        }

        return false;
    }

    private static BusinessErrorException InvalidDirectory()
        => BusinessErrorException.Invalid(
            "invalid_acme_directory",
            "ACME 目录只能是 letsencrypt-staging、letsencrypt-production、HTTPS 自定义目录，或回环/内网的 HTTP 自定义目录。");

    private static void ValidateCredentials(string provider, JsonObject credentials)
    {
        if (provider == CertificateIssuerProviders.Cloudflare)
        {
            if (string.IsNullOrWhiteSpace(credentials["apiToken"]?.GetValue<string>()))
            {
                throw BusinessErrorException.Invalid("invalid_credentials", "Cloudflare 凭据需要 apiToken。");
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(credentials["accessKeyId"]?.GetValue<string>())
            || string.IsNullOrWhiteSpace(credentials["accessKeySecret"]?.GetValue<string>()))
        {
            throw BusinessErrorException.Invalid(
                "invalid_credentials",
                "阿里云凭据需要 accessKeyId 与 accessKeySecret。");
        }
    }

    private sealed record IssuerValues(
        string Name,
        string Provider,
        string AcmeDirectory,
        string AccountEmail,
        int RenewalLeadDays,
        JsonObject? Credentials);
}
