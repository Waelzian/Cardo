using Cardo.IdpHost.Infrastructure;
using System.Net;
using System.Text.Json;
using Cardo.Data;
using Cardo.Identity;
using Cardo.Identity.Security;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.IdpHost.Composition;

internal static class IdpHostServiceComposition
{
    public static bool ConfigureFoundation(WebApplicationBuilder builder)
    {
        Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

        var useForwardedHeaders = builder.AddCardoForwardedHeaders();

        var connectionString = builder.Configuration.GetConnectionString("Idp");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Idp。");
        }

        builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));

        builder.Services.AddDbContext<IdpDbContext>((serviceProvider, options) =>
        {
            options.UseNpgsql(serviceProvider.GetRequiredService<NpgsqlDataSource>());
            options.UseSnakeCaseNamingConvention();
        });

        builder.Services.AddSingleton<IClock, Cardo.Shared.Abstractions.SystemClock>();
        builder.Services.AddHttpContextAccessor();
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new UtcDateTimeOffsetConverter()));

        builder.Services.AddCardoDataProtection(
            builder.Configuration,
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Cardo",
                "keys"),
            requireCertificate: !builder.Environment.IsDevelopment());

        builder.Services.AddOptions<IdpOptions>()
            .Bind(builder.Configuration.GetSection(IdpOptions.SectionName));
        builder.Services.Configure<TokenMappingOptions>(
            builder.Configuration.GetSection(TokenMappingOptions.SectionName));
        builder.Services.Configure<DatabaseProbeOptions>(options => options.ConnectionStringName = "Idp");

        builder.Services.AddMemoryCache();
        builder.Services.AddIdentity();
        builder.Services.AddCardoRateLimiting();
        builder.Services.AddCardoApiErrors(builder.Configuration);
        builder.Services.AddSingleton<Cardo.Platform.Health.BackgroundServiceHealthRegistry>();
        builder.Services.AddHealthChecks()
            .AddCheck<Cardo.IdpHost.Infrastructure.IdpDatabaseHealthCheck>("database", tags: ["ready"])
            .AddCheck<Cardo.IdpHost.Infrastructure.IdpConfigurationHealthCheck>("configuration", tags: ["ready"])
            .AddCheck<Cardo.IdpHost.Infrastructure.IdpRedisTokenMappingHealthCheck>("redis", tags: ["ready"])
            .AddCheck<Cardo.IdpHost.Infrastructure.IdpInitializedHealthCheck>("initialized", tags: ["ready"])
            .AddCheck<Cardo.Platform.Health.BackgroundServiceHealthCheck>("background-services", tags: ["ready"]);

        return useForwardedHeaders;
    }

    public static void ConfigureAuthentication(WebApplicationBuilder builder)
    {
        builder.Services
            .AddAuthentication(CardoDefaults.SessionScheme)
            .AddScheme<AuthenticationSchemeOptions, IdpSessionAuthenticationHandler>(
                CardoDefaults.SessionScheme,
                _ => { })
            .AddScheme<AuthenticationSchemeOptions, IdpAccessTokenAuthenticationHandler>(
                CardoDefaults.IdpAccessTokenScheme,
                _ => { });

        builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuthorizationResultHandler>();

        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy(CardoDefaults.AccountSessionPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.SessionScheme)
                .RequireAuthenticatedUser());

            options.AddPolicy(CardoDefaults.AccountApiPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.IdpAccessTokenScheme)
                .RequireAuthenticatedUser());

            // 账户凭据（Step-up、TOTP 绑定）接受浏览器会话，或 BFF 转发的首方面板令牌。
            // 普通业务 access token 没有面板标记，不能借此改动用户凭据。
            options.AddPolicy(CardoDefaults.AccountPanelPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.IdpAccessTokenScheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim(CardoDefaults.PanelTokenClaim, "true")
                    || !context.User.HasClaim(claim => claim.Type == CardoDefaults.ClientIdClaim)));

            options.AddPolicy(CardoDefaults.SensitivePolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.IdpAccessTokenScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new SensitiveOperationRequirement()));

            foreach (var permission in CardoPermissions.All)
            {
                options.AddPolicy(PermissionPolicies.For(permission), policy =>
                    policy.AddAuthenticationSchemes(CardoDefaults.SessionScheme, CardoDefaults.IdpAccessTokenScheme)
                        .RequireAuthenticatedUser()
                        .RequireAssertion(context =>
                            context.User.HasClaim(CardoDefaults.PermissionClaim, permission)
                            || context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin)));
            }
        });
    }
}
