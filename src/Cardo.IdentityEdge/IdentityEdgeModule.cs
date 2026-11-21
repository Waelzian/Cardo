using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace Cardo.IdentityEdge;

/// <summary>
/// 身份边缘只注册令牌兑换链路需要的服务：不启动 OIDC 清理任务，也不挂任何控制面端点。
/// </summary>
public static class IdentityEdgeModule
{
    public static IServiceCollection AddIdentityEdgeCore(this IServiceCollection services)
    {
        services.AddScoped<AccessTokenStore>();
        services.AddScoped<ClientStore>();
        services.AddScoped<ConsentService>();
        services.AddScoped<SigningKeyService>();
        services.AddScoped<OidcIssuerAccessor>();
        services.AddSingleton<TokenRevocationStore>();
        services.AddSingleton<IInternalTokenCache, InMemoryInternalTokenCache>();
        services.AddSingleton<IRevocationSet, DatabaseRevocationSet>();
        services.AddScoped<InternalTokenIssuer>();
        services.AddScoped<InternalTokenService>();
        services.AddScoped<IOpaqueTokenExchange, OpaqueTokenExchange>();

        return services;
    }

    public static IServiceCollection AddRoutePolicyReader(this IServiceCollection services)
    {
        services.AddSingleton<RoutePolicyReader>();
        return services;
    }
}
