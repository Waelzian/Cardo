using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Platform.Security;

/// <summary>
/// Data Protection 密钥环的统一装配：密钥目录必须可持久化且不在源码树内；
/// 配置了证书时用证书加密密钥环，非 Development 环境强制要求证书。
/// Host、IdentityEdge 与种子工具共用，保证同一份密钥环可互相解密。
/// </summary>
public static class CardoDataProtection
{
    public static IServiceCollection AddCardoDataProtection(
        this IServiceCollection services,
        IConfiguration configuration,
        string? fallbackKeysPath,
        bool requireCertificate)
        => services.AddCardoDataProtection(
            DataProtectionSettings.FromConfiguration(configuration, fallbackKeysPath, requireCertificate));

    public static IServiceCollection AddCardoDataProtection(
        this IServiceCollection services,
        DataProtectionSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.KeysPath))
        {
            throw new InvalidOperationException(
                "DataProtection:KeysPath 未配置；密钥环必须放在可持久化目录，不能落进源码树。");
        }

        var directory = new DirectoryInfo(settings.KeysPath);
        directory.Create();

        var builder = services
            .AddDataProtection()
            .SetApplicationName("cardo")
            .PersistKeysToFileSystem(directory);

        if (!string.IsNullOrWhiteSpace(settings.CertificatePath))
        {
            var certificatePath = Path.GetFullPath(settings.CertificatePath);
            if (!File.Exists(certificatePath))
            {
                throw new InvalidOperationException(
                    $"DataProtection:CertificatePath 指向的证书不存在：{certificatePath}");
            }

            var certificate = X509CertificateLoader.LoadPkcs12FromFile(
                certificatePath,
                settings.CertificatePassword,
                X509KeyStorageFlags.EphemeralKeySet);
            builder.ProtectKeysWithCertificate(certificate);
        }
        else if (settings.RequireCertificate)
        {
            throw new InvalidOperationException(
                "非 Development 环境必须配置 DataProtection:CertificatePath；"
                + "密钥环不允许以明文落盘。");
        }

        return services;
    }
}

/// <summary>密钥环路径与证书参数；证书为空时仅允许在 Development 使用。</summary>
public sealed record DataProtectionSettings(
    string KeysPath,
    string? CertificatePath,
    string? CertificatePassword,
    bool RequireCertificate)
{
    public static DataProtectionSettings FromConfiguration(
        IConfiguration configuration,
        string? fallbackKeysPath,
        bool requireCertificate)
        => new(
            configuration["DataProtection:KeysPath"] ?? fallbackKeysPath ?? string.Empty,
            configuration["DataProtection:CertificatePath"],
            configuration["DataProtection:CertificatePassword"],
            requireCertificate);
}
