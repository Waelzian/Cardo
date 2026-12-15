using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Apps;
using Cardo.Certificates;
using Cardo.ControlPanel;
using Cardo.Data;
using Cardo.GatewayControl;
using Cardo.GatewayControl.Security;
using Cardo.Host.Infrastructure;
using Cardo.Host.PanelAuth;
using Cardo.Observability;
using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Platform.Security;
using Cardo.ServerControl;
using Cardo.ServerControl.Grpc;
using Cardo.ServerControl.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.Host.Composition;

internal static class HostKestrelComposition
{
    public static int Configure(WebApplicationBuilder builder)
    {
        // 监听端口由 Platform 配置节显式创建；Kestrel:Endpoints 会绕过端口校验，不允许使用。
        if (builder.Configuration.GetSection("Kestrel:Endpoints").Exists())
        {
            throw new InvalidOperationException(
                "不支持 Kestrel:Endpoints 配置；监听端口必须通过 Platform 配置节显式创建。");
        }

        var listenPort = ParsePort(builder.Configuration["Platform:ListenPort"], 5080, "Platform:ListenPort");
        var listenAddress = builder.Configuration["Platform:ListenAddress"] ?? "localhost";
        var agentPort = ParsePort(builder.Configuration["Platform:AgentListenPort"], 5443, "Platform:AgentListenPort");
        var agentAddress = builder.Configuration["Platform:AgentListenAddress"] ?? "127.0.0.1";
        var agentCertificate = LoadAgentCertificate(builder.Configuration, builder.Environment);
        builder.Services.AddSingleton(new AgentEndpointCertificate(agentCertificate));

        builder.WebHost.ConfigureKestrel(options =>
        {
            HostLimits.Apply(options, builder.Configuration);
            Listen(options, listenAddress, listenPort);
            ListenHttps(options, agentAddress, agentPort, agentCertificate);
        });

        return agentPort;
    }

    private static int ParsePort(string? value, int fallback, string key)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return int.TryParse(value, out var port) && port is >= 1 and <= 65535
            ? port
            : throw new InvalidOperationException($"{key} 必须在 1 到 65535 之间。");
    }

    private static X509Certificate2 LoadAgentCertificate(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var path = configuration["Platform:AgentCertificatePath"];
        var password = configuration["Platform:AgentCertificatePassword"] ?? string.Empty;

        if (string.IsNullOrWhiteSpace(path))
        {
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException("非 Development 必须配置 Platform:AgentCertificatePath。");
            }

            path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Cardo",
                "agent",
                "server.pfx");
        }

        if (!File.Exists(path))
        {
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException($"代理监听证书不存在：{path}。");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest(
                "CN=cardo-agent-endpoint",
                rsa,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);

            var san = new SubjectAlternativeNameBuilder();
            san.AddDnsName("localhost");
            san.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(san.Build());
            request.CertificateExtensions.Add(
                new X509KeyUsageExtension(
                    X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
                    false));
            request.CertificateExtensions.Add(
                new X509EnhancedKeyUsageExtension(
                    new OidCollection { new("1.3.6.1.5.5.7.3.1") },
                    false));

            using var generated = request.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow.AddYears(2));

            File.WriteAllBytes(path, generated.Export(X509ContentType.Pfx, password));
        }

        return X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.Exportable);
    }

    private static void ListenHttps(KestrelServerOptions options, string address, int port, X509Certificate2 certificate)
    {
        var https = new HttpsConnectionAdapterOptions
        {
            ServerCertificate = certificate,
            ClientCertificateMode = ClientCertificateMode.AllowCertificate,
            ClientCertificateValidation = (_, _, _) => true,
            SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        };

        void Configure(ListenOptions listen) => listen.UseHttps(https);

        if (string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            options.ListenLocalhost(port, Configure);
            return;
        }

        if (address is "0.0.0.0" or "*" or "::" or "[::]")
        {
            options.ListenAnyIP(port, Configure);
            return;
        }

        if (IPAddress.TryParse(address, out var ip))
        {
            options.Listen(ip, port, Configure);
            return;
        }

        throw new InvalidOperationException($"无法解析代理监听地址：{address}。");
    }

    private static void Listen(KestrelServerOptions options, string address, int port)
    {
        if (string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            options.ListenLocalhost(port);
            return;
        }

        if (address is "0.0.0.0" or "*" or "::" or "[::]")
        {
            options.ListenAnyIP(port);
            return;
        }

        if (IPAddress.TryParse(address, out var ip))
        {
            options.Listen(ip, port);
            return;
        }

        throw new InvalidOperationException($"无法解析监听地址：{address}。");
    }
}
