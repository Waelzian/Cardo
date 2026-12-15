using System.Security.Cryptography;
using Cardo.Identity.Settings;
using System.Text;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace Cardo.Identity.Services;

public sealed partial class TokenIssuer
{
    public async Task<string> BuildIdTokenAsync(
        User user,
        OidcClient client,
        IReadOnlyList<string> scopes,
        string accessToken,
        string? nonce,
        DateTimeOffset authTime,
        IReadOnlyList<string> amr,
        Guid sid,
        OidcSettings settings,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var lifetime = client.IdTokenLifetimeSeconds ?? settings.IdTokenLifetimeSeconds;
        lifetime = Math.Clamp(lifetime, 60, OidcSettings.MaxIdTokenLifetimeSeconds);

        var claims = new Dictionary<string, object>
        {
            ["sub"] = user.Id.ToString(),
            ["auth_time"] = authTime.ToUnixTimeSeconds(),
            ["azp"] = client.ClientId,
            ["amr"] = amr.ToArray(),
            ["sid"] = sid.ToString(),
            ["at_hash"] = ComputeAtHash(accessToken),
        };

        if (!string.IsNullOrEmpty(nonce))
        {
            claims["nonce"] = nonce;
        }

        if (scopes.Contains(CardoScopes.Profile, StringComparer.Ordinal))
        {
            claims["name"] = user.DisplayName;
            claims["preferred_username"] = user.UserName;
            claims["updated_at"] = user.UpdatedAt.ToUnixTimeSeconds();
        }

        if (scopes.Contains(CardoScopes.Email, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(user.Email))
        {
            claims["email"] = user.Email;
            claims["email_verified"] = user.EmailVerifiedAt is not null;
        }

        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
        var key = await signingKeys.GetActiveAsync(cancellationToken);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = client.ClientId,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.AddSeconds(lifetime).UtcDateTime,
            SigningCredentials = key.Credentials,
            Claims = claims,
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private async Task<int> ResolveAccessLifetimeAsync(
        OidcClient client,
        string? resourceIdentifier,
        OidcSettings settings,
        CancellationToken cancellationToken)
    {
        int? resourceLifetime = null;

        if (!string.IsNullOrWhiteSpace(resourceIdentifier)
            && resourceIdentifier.StartsWith(CardoResourceIdentifiers.Prefix, StringComparison.Ordinal))
        {
            resourceLifetime = await db.OidcResources
                .AsNoTracking()
                .Where(x => x.Identifier == resourceIdentifier)
                .Select(x => x.AccessTokenLifetimeSeconds)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var seconds = client.AccessTokenLifetimeSeconds
                      ?? resourceLifetime
                      ?? settings.AccessTokenLifetimeSeconds;

        return Math.Clamp(seconds, 60, OidcSettings.MaxAccessTokenLifetimeSeconds);
    }

    private static string ComputeAtHash(string accessToken)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(accessToken));
        return WebEncoders.Base64UrlEncode(hash[..16]);
    }
}
