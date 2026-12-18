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

internal static class HostAuthenticationComposition
{
    public static void Configure(WebApplicationBuilder builder)
    {
        builder.Services
            .AddAuthentication(CardoDefaults.PanelSessionScheme)
            .AddScheme<AuthenticationSchemeOptions, PanelAuthenticationHandler>(
                CardoDefaults.PanelSessionScheme,
                _ => { })
            .AddScheme<AuthenticationSchemeOptions, PanelBearerAuthenticationHandler>(
                CardoDefaults.BearerScheme,
                _ => { })
            .AddScheme<AuthenticationSchemeOptions, AgentCertificateAuthenticationHandler>(
                CardoDefaults.AgentScheme,
                _ => { })
            .AddScheme<AuthenticationSchemeOptions, ServerAgentAuthenticationHandler>(
                CardoDefaults.ServerAgentScheme,
                _ => { });

        builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, AuthorizationResultHandler>();

        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy(CardoDefaults.AccountSessionPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme)
                .RequireAuthenticatedUser());

            options.AddPolicy(CardoDefaults.AccountApiPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme, CardoDefaults.BearerScheme)
                .RequireAuthenticatedUser());

            options.AddPolicy(CardoDefaults.SensitivePolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme, CardoDefaults.BearerScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new SensitiveOperationRequirement()));

            options.AddPolicy(CardoDefaults.AgentPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.AgentScheme)
                .RequireAuthenticatedUser());

            options.AddPolicy(CardoDefaults.ServerAgentPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.ServerAgentScheme)
                .RequireAuthenticatedUser());

            options.AddPolicy(CardoDefaults.ControlAgentPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.AgentScheme, CardoDefaults.ServerAgentScheme)
                .RequireAuthenticatedUser());

            options.AddPolicy(CardoDefaults.CertificateIssuersReadPolicy, policy => policy
                .AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme, CardoDefaults.BearerScheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformSettingsRead)
                    || context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.CertificatesRead)
                    || context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin)));

            foreach (var permission in CardoPermissions.All)
            {
                options.AddPolicy(PermissionPolicies.For(permission), policy =>
                    policy.AddAuthenticationSchemes(CardoDefaults.PanelSessionScheme, CardoDefaults.BearerScheme)
                        .RequireAuthenticatedUser()
                        .RequireAssertion(context =>
                            context.User.HasClaim(CardoDefaults.PermissionClaim, permission)
                            || context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin)));
            }
        });
    }
}
