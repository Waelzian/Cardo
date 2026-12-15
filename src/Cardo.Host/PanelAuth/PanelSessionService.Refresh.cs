using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Security;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

public sealed partial class PanelSessionService
{
    private async Task<PanelSession?> RefreshAsync(
        PanelSession session,
        CancellationToken cancellationToken)
    {
        var refreshToken = protector.Unprotect(session.RefreshTokenProtected);
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            await store.RevokeAsync(session.Sid, clock.UtcNow, cancellationToken);
            return null;
        }

        PanelTokenSet tokens;

        try
        {
            tokens = await oidc.RefreshAsync(refreshToken, cancellationToken);
        }
        catch (BusinessErrorException)
        {
            await store.RevokeAsync(session.Sid, clock.UtcNow, cancellationToken);
            return null;
        }

        var now = clock.UtcNow;
        var refreshTokenValue = string.IsNullOrWhiteSpace(tokens.RefreshToken)
            ? refreshToken
            : tokens.RefreshToken;

        await store.UpdateTokensAsync(
            session.Sid,
            protector.Protect(tokens.AccessToken),
            protector.Protect(refreshTokenValue),
            session.IdTokenProtected,
            tokens.Scope,
            now.AddSeconds(Math.Max(30, tokens.ExpiresIn)),
            session.RefreshTokenExpiresAt,
            session.ElevatedAt,
            session.Amr,
            now,
            cancellationToken);

        return await store.FindActiveAsync(session.Sid, cancellationToken);
    }

    private async Task<PanelIntrospection> IntrospectAsync(string accessToken, CancellationToken cancellationToken)
    {
        var key = "cardo.panel.introspect:" + TokenHash.Compute(accessToken);
        if (cache.TryGetValue(key, out PanelIntrospection? cached) && cached is not null)
        {
            return cached;
        }

        var introspection = await oidc.IntrospectAsync(accessToken, cancellationToken);
        cache.Set(key, introspection, IntrospectionCacheLifetime);
        return introspection;
    }
}
