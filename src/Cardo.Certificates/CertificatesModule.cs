using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Background;
using Cardo.Certificates.Endpoints;
using Cardo.Certificates.Security;
using Cardo.Certificates.Security.Dns;
using Cardo.Certificates.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Certificates;

public static class CertificatesModule
{
    public static IServiceCollection AddCertificates(this IServiceCollection services)
    {
        services.AddSingleton<CertificateSecretProtector>();
        services.AddHttpClient<CloudflareDnsProvider>();
        services.AddScoped<AliyunDnsProvider>();
        services.AddScoped<DnspodDnsProvider>();
        services.AddScoped<Route53DnsProvider>();
        services.AddHttpClient<WebhookDnsProvider>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
            });
        services.AddScoped<DnsProviderResolver>();
        services.AddScoped<DnsPropagation>();

        services.AddScoped<CertificateIssuerService>();
        services.AddScoped<CertificateIssuerTestService>();
        services.AddScoped<AcmeContextFactory>();
        services.AddScoped<AcmeOrderRunner>();
        services.AddScoped<AcmeCertificateService>();
        services.AddScoped<CertificateInventoryService>();
        services.AddScoped<CertificateInventoryQueryService>();

        services.AddScoped<ICertificateQuery, CertificateLookupService>();

        services.AddSingleton<AcmeIssuanceQueue>();
        services.AddHostedService(provider => provider.GetRequiredService<AcmeIssuanceQueue>());
        services.AddHostedService<AcmeOrderRecoveryService>();
        services.AddHostedService<CertificateRenewalService>();

        return services;
    }

    public static IEndpointRouteBuilder MapCertificatesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapCertificateCenterEndpoints();
        app.MapCertificateIssuerEndpoints();
        return app;
    }
}
